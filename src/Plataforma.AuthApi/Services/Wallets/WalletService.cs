using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>What webhook processing did.</summary>
public enum WebhookProcessingOutcome
{
    /// <summary>The event was applied (or recorded as not applicable).</summary>
    Processed,

    /// <summary>The same event had already been processed.</summary>
    Duplicate,

    /// <summary>The event is not relevant (unknown type, other environment, test ping).</summary>
    Ignored
}

/// <summary>Result of processing one webhook delivery.</summary>
public sealed record WebhookProcessingResult(WebhookProcessingOutcome Outcome, string Detail);

/// <summary>
/// Wallet balance, statement, Pix top-ups and withdrawals, and paying for games with the balance.
/// </summary>
public interface IWalletService
{
    /// <summary>Gets the balance, inventory value and limits.</summary>
    Task<WalletSummaryResponse> GetSummaryAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Lists statement lines, newest first.</summary>
    Task<IReadOnlyList<WalletTransactionResponse>> ListTransactionsAsync(
        Guid userId, int limit, DateTimeOffset? before, CancellationToken cancellationToken);

    /// <summary>Creates (or reuses) a Pix charge to top up the wallet.</summary>
    Task<ServiceResult<WalletDepositResponse>> CreateDepositAsync(Guid userId, int amountCents, CancellationToken cancellationToken);

    /// <summary>Gets one of the player's top-ups.</summary>
    Task<WalletDepositResponse?> GetDepositAsync(Guid userId, Guid depositId, CancellationToken cancellationToken);

    /// <summary>Reserves the amount and creates a withdrawal to a Pix key.</summary>
    Task<ServiceResult<WalletWithdrawalResponse>> RequestWithdrawalAsync(
        Guid userId, int amountCents, string? pixKey, string? pixKeyType, CancellationToken cancellationToken);

    /// <summary>Lists the player's withdrawals.</summary>
    Task<IReadOnlyList<WalletWithdrawalResponse>> ListWithdrawalsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Lists withdrawals for administrators, with fraud-review context.</summary>
    Task<IReadOnlyList<AdminWithdrawalResponse>> ListWithdrawalsForReviewAsync(
        WalletWithdrawalStatus status, CancellationToken cancellationToken);

    /// <summary>
    /// Approves a pending withdrawal. In <c>Woovi</c> payout mode the Pix is sent through the API; in <c>Manual</c>
    /// mode the administrator already paid it in the Woovi panel and the withdrawal is marked as completed.
    /// </summary>
    Task<ServiceResult<WalletWithdrawalResponse>> ApproveWithdrawalAsync(
        Guid withdrawalId, Guid adminUserId, string? endToEndId, CancellationToken cancellationToken);

    /// <summary>
    /// In <c>WooviPanel</c> mode without platform approval, sends withdrawals still waiting here (e.g. created before
    /// the mode changed) to Woovi as payments pending approval in the panel. Returns how many were sent.
    /// </summary>
    Task<int> DispatchPendingWithdrawalsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Moves to review the withdrawals left in Processing without a confirmed payment request (the process stopped
    /// between the status change and the Woovi call). Never reverses them: the request may still have reached Woovi.
    /// </summary>
    Task<int> FlagStalledPayoutsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asks Woovi for the state of recent open top-ups and applies paid or expired charges exactly like their
    /// webhooks would (same deduplication), so a paid Pix is credited even when the webhook never arrives.
    /// Returns how many deposits changed state.
    /// </summary>
    Task<int> ReconcileOpenDepositsAsync(CancellationToken cancellationToken);

    /// <summary>Rejects a pending withdrawal and returns the amount to the wallet.</summary>
    Task<ServiceResult<WalletWithdrawalResponse>> RejectWithdrawalAsync(
        Guid withdrawalId, Guid adminUserId, string? reason, CancellationToken cancellationToken);

    /// <summary>Buys paid store games with the wallet balance.</summary>
    Task<ServiceResult<StoreCheckoutResultResponse>> PurchaseGamesAsync(
        Guid userId, IReadOnlyList<string> gameSlugs, CancellationToken cancellationToken);

    /// <summary>Applies a webhook whose signature was already verified. Safe to call repeatedly.</summary>
    Task<WebhookProcessingResult> ProcessWooviWebhookAsync(WooviWebhookEvent webhookEvent, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class WalletService(
    PlatformDbContext database,
    WalletLedger ledger,
    IWooviClient wooviClient,
    IOptions<WooviOptions> configuredWoovi,
    IOptions<WalletOptions> configuredWallet,
    TimeProvider timeProvider,
    ILogger<WalletService> logger) : IWalletService
{
    /// <summary>Provider name stored on deposits, withdrawals and webhook records.</summary>
    public const string ProviderName = "Woovi";

    /// <summary>Entitlement grant type for games bought with the wallet.</summary>
    public const string WalletPurchaseGrantType = "WalletPurchase";

    private const string CollectorAchievementCode = "ONFIRE_COLLECTOR";
    private static readonly TimeSpan MinimumRemainingTimeToReuse = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ReconcileLookback = TimeSpan.FromHours(24);
    private const int ReconcileBatchSize = 50;

    private readonly WooviOptions woovi = configuredWoovi.Value;
    private readonly WalletOptions rules = configuredWallet.Value;

    /// <summary>Appends the real Woovi failure to a user-facing message when debugging is enabled.</summary>
    private string WithDiagnostic(string message, WooviApiException exception) =>
        woovi.ExposeProviderErrors ? $"{message} [debug: {exception.Diagnostic}]" : message;

    /// <inheritdoc />
    public async Task<WalletSummaryResponse> GetSummaryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var balance = await ledger.ReadBalanceAsync(userId, cancellationToken);
        // Aggregated in the database: an inventory can hold many copies.
        var inventory = await (
                from copy in database.UserInventoryItems.AsNoTracking()
                join item in database.GameItems.AsNoTracking() on copy.ItemId equals item.Id
                where copy.UserId == userId
                group (long)(item.MarketPriceCents ?? item.ReferencePriceCents) by copy.UserId into owned
                select new { Total = owned.Sum(), Count = owned.Count() })
            .FirstOrDefaultAsync(cancellationToken);
        var pendingWithdrawalCents = await database.WalletWithdrawals
            .AsNoTracking()
            .Where(withdrawal => withdrawal.UserId == userId
                && (withdrawal.Status == WalletWithdrawalStatus.PendingApproval
                    || withdrawal.Status == WalletWithdrawalStatus.Processing
                    || withdrawal.Status == WalletWithdrawalStatus.RequiresReview))
            .SumAsync(withdrawal => (long)withdrawal.AmountCents, cancellationToken);

        return new WalletSummaryResponse(
            balance,
            inventory?.Total ?? 0,
            inventory?.Count ?? 0,
            pendingWithdrawalCents,
            new WalletLimitsResponse(
                woovi.IsConfigured,
                rules.MinDepositCents,
                rules.MaxDepositCents,
                rules.WithdrawalsEnabled && (rules.IsManualPayout || woovi.IsConfigured),
                rules.WithdrawalsRequireApproval,
                rules.NormalizedPayoutMode,
                rules.MinWithdrawalCents,
                rules.MaxWithdrawalCents,
                rules.DailyWithdrawalLimitCents,
                rules.MarketFeePercent,
                rules.ListingMinPercentOfReference,
                rules.ListingMaxPercentOfReference,
                rules.WithdrawalsRequireTwoFactor));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WalletTransactionResponse>> ListTransactionsAsync(
        Guid userId,
        int limit,
        DateTimeOffset? before,
        CancellationToken cancellationToken)
    {
        var query = database.WalletTransactions.AsNoTracking().Where(transaction => transaction.UserId == userId);
        if (before is { } cursor)
        {
            var cursorUtc = cursor.UtcDateTime;
            query = query.Where(transaction => transaction.CreatedAtUtc < cursorUtc);
        }

        var rows = await query
            .OrderByDescending(transaction => transaction.CreatedAtUtc)
            .ThenByDescending(transaction => transaction.BalanceAfterCents)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

        return rows.Select(row => new WalletTransactionResponse(
                row.Id,
                row.Type,
                row.AmountCents,
                row.BalanceAfterCents,
                row.FeeCents,
                row.Description,
                AsUtc(row.CreatedAtUtc)))
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<ServiceResult<WalletDepositResponse>> CreateDepositAsync(
        Guid userId,
        int amountCents,
        CancellationToken cancellationToken)
    {
        if (!woovi.IsConfigured)
        {
            return ServiceResult<WalletDepositResponse>.Fail(ServiceResultStatus.Unavailable, "Recarga via Pix indisponível no momento.");
        }

        if (amountCents < rules.MinDepositCents || amountCents > rules.MaxDepositCents)
        {
            return ServiceResult<WalletDepositResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"A recarga deve ficar entre {StorePricing.FormatBrl(rules.MinDepositCents)} e {StorePricing.FormatBrl(rules.MaxDepositCents)}.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var minimumExpiry = nowUtc + MinimumRemainingTimeToReuse;
        var reusable = await database.WalletDeposits
            .AsNoTracking()
            .Where(deposit => deposit.UserId == userId
                && deposit.Status == WalletDepositStatus.Pending
                && deposit.AmountCents == amountCents
                && deposit.PixBrCode != null
                && deposit.ExpiresAtUtc > minimumExpiry)
            .OrderByDescending(deposit => deposit.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (reusable is not null)
        {
            return ServiceResult<WalletDepositResponse>.Ok(ToResponse(reusable, nowUtc));
        }

        var created = new WalletDeposit
        {
            UserId = userId,
            AmountCents = amountCents,
            Status = WalletDepositStatus.Pending,
            Provider = ProviderName,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        created.ProviderCorrelationId = created.Id.ToString();

        // Persist before calling Woovi, so a webhook can never arrive for a deposit we do not know.
        database.WalletDeposits.Add(created);
        await database.SaveChangesAsync(cancellationToken);

        WooviCharge charge;
        try
        {
            charge = await wooviClient.CreateChargeAsync(
                new WooviCreateChargeRequest(created.ProviderCorrelationId, amountCents, woovi.ChargeComment, woovi.ChargeExpiresInSeconds),
                cancellationToken);
        }
        catch (WooviApiException exception)
        {
            logger.LogWarning(exception, "Pix charge creation failed for deposit {DepositId}.", created.Id);
            created.Status = WalletDepositStatus.Failed;
            created.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
            await database.SaveChangesAsync(CancellationToken.None);
            return ServiceResult<WalletDepositResponse>.Fail(
                ServiceResultStatus.ProviderError,
                WithDiagnostic("Não foi possível gerar o Pix. Tente novamente em instantes.", exception));
        }

        created.ProviderChargeId = charge.GlobalId;
        created.PixBrCode = charge.BrCode;
        created.PixQrCodeImageUrl = charge.QrCodeImageUrl;
        created.PaymentLinkUrl = charge.PaymentLinkUrl;
        created.ExpiresAtUtc = charge.ExpiresAt?.UtcDateTime ?? nowUtc.AddSeconds(woovi.ChargeExpiresInSeconds);
        created.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        // The charge exists at Woovi now: store it even if the request was cancelled meanwhile.
        await database.SaveChangesAsync(CancellationToken.None);

        return ServiceResult<WalletDepositResponse>.Created(ToResponse(created, nowUtc));
    }

    /// <inheritdoc />
    public async Task<WalletDepositResponse?> GetDepositAsync(Guid userId, Guid depositId, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // Conditional update: never overwrite a payment a webhook confirmed concurrently.
        await database.WalletDeposits
            .Where(deposit => deposit.Id == depositId
                && deposit.UserId == userId
                && deposit.Status == WalletDepositStatus.Pending
                && deposit.ExpiresAtUtc != null
                && deposit.ExpiresAtUtc <= nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(deposit => deposit.Status, WalletDepositStatus.Expired)
                    .SetProperty(deposit => deposit.UpdatedAtUtc, nowUtc),
                cancellationToken);

        var found = await database.WalletDeposits
            .AsNoTracking()
            .SingleOrDefaultAsync(deposit => deposit.Id == depositId && deposit.UserId == userId, cancellationToken);
        return found is null ? null : ToResponse(found, nowUtc);
    }

    /// <inheritdoc />
    public async Task<ServiceResult<WalletWithdrawalResponse>> RequestWithdrawalAsync(
        Guid userId,
        int amountCents,
        string? pixKey,
        string? pixKeyType,
        CancellationToken cancellationToken)
    {
        if (!rules.WithdrawalsEnabled || (!rules.IsManualPayout && !woovi.IsConfigured))
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.Unavailable, "Saques via Pix indisponíveis no momento.");
        }

        if (amountCents < rules.MinWithdrawalCents || amountCents > rules.MaxWithdrawalCents)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"O saque deve ficar entre {StorePricing.FormatBrl(rules.MinWithdrawalCents)} e {StorePricing.FormatBrl(rules.MaxWithdrawalCents)}.");
        }

        var (key, type, keyError) = PixKey.Normalize(pixKeyType, pixKey);
        if (key is null || type is null)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.ValidationFailed, keyError!);
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var dayStartUtc = nowUtc.Date;

        var withdrawal = new WalletWithdrawal
        {
            UserId = userId,
            AmountCents = amountCents,
            PixKey = key,
            PixKeyType = type,
            Status = WalletWithdrawalStatus.PendingApproval,
            Provider = ProviderName,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        withdrawal.ProviderCorrelationId = withdrawal.Id.ToString();

        await using (var transaction = await database.Database.BeginTransactionAsync(cancellationToken))
        {
            // Lock this player's wallet row first: their withdrawal requests are then checked one at a time, so
            // parallel requests cannot all pass the daily limit before any of them is recorded.
            var locked = await database.Wallets
                .Where(wallet => wallet.UserId == userId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(wallet => wallet.UpdatedAtUtc, nowUtc), cancellationToken);
            if (locked == 0)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return ServiceResult<WalletWithdrawalResponse>.Fail(
                    ServiceResultStatus.InsufficientFunds,
                    $"Saldo insuficiente. Disponível: {StorePricing.FormatBrl(0)}.");
            }

            var withdrawnToday = await database.WalletWithdrawals
                .AsNoTracking()
                .Where(entry => entry.UserId == userId
                    && entry.CreatedAtUtc >= dayStartUtc
                    && entry.Status != WalletWithdrawalStatus.Failed
                    && entry.Status != WalletWithdrawalStatus.Rejected)
                .Select(entry => entry.AmountCents)
                .ToListAsync(cancellationToken);
            if (withdrawnToday.Sum(value => (long)value) + amountCents > rules.DailyWithdrawalLimitCents)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return ServiceResult<WalletWithdrawalResponse>.Fail(
                    ServiceResultStatus.ValidationFailed,
                    $"Limite diário de saque: {StorePricing.FormatBrl(rules.DailyWithdrawalLimitCents)}.");
            }

            database.WalletWithdrawals.Add(withdrawal);
            await database.SaveChangesAsync(cancellationToken);

            // The amount leaves the balance now, so it cannot be spent while the withdrawal is pending.
            var posted = await ledger.PostAsync(
                new LedgerEntry(
                    userId,
                    WalletTransactionType.Withdrawal,
                    -amountCents,
                    $"Saque via Pix ({PixKey.Mask(type, key)})",
                    $"withdrawal:{withdrawal.Id}",
                    "Withdrawal",
                    withdrawal.Id),
                cancellationToken);
            if (posted.Status == LedgerPostStatus.InsufficientFunds)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                database.ChangeTracker.Clear();
                return ServiceResult<WalletWithdrawalResponse>.Fail(
                    ServiceResultStatus.InsufficientFunds,
                    $"Saldo insuficiente. Disponível: {StorePricing.FormatBrl(posted.BalanceCents)}.");
            }

            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Withdrawal {WithdrawalId} of {AmountCents} cents requested by {UserId}.", withdrawal.Id, amountCents, userId);

        if (!rules.WithdrawalsRequireApproval)
        {
            var sent = await StartPayoutAsync(withdrawal.Id, reviewerUserId: null, cancellationToken);
            return sent.Status is ServiceResultStatus.Ok
                ? ServiceResult<WalletWithdrawalResponse>.Created(sent.Value!)
                : sent;
        }

        return ServiceResult<WalletWithdrawalResponse>.Created(ToResponse(withdrawal));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WalletWithdrawalResponse>> ListWithdrawalsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await database.WalletWithdrawals
            .AsNoTracking()
            .Where(withdrawal => withdrawal.UserId == userId)
            .OrderByDescending(withdrawal => withdrawal.CreatedAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken);
        return rows.Select(ToResponse).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminWithdrawalResponse>> ListWithdrawalsForReviewAsync(
        WalletWithdrawalStatus status,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from withdrawal in database.WalletWithdrawals.AsNoTracking()
            join user in database.Users.AsNoTracking() on withdrawal.UserId equals user.Id
            where withdrawal.Status == status
            orderby withdrawal.CreatedAtUtc
            select new { withdrawal, user.PlayerName, user.Email })
            .Take(100)
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(row => row.withdrawal.UserId).Distinct().ToArray();
        var sinceUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-30);
        var balances = await database.Wallets
            .AsNoTracking()
            .Where(wallet => userIds.Contains(wallet.UserId))
            .ToDictionaryAsync(wallet => wallet.UserId, wallet => wallet.BalanceCents, cancellationToken);
        var recent = await database.WalletTransactions
            .AsNoTracking()
            .Where(transaction => userIds.Contains(transaction.UserId)
                && transaction.CreatedAtUtc >= sinceUtc
                && (transaction.Type == WalletTransactionType.Deposit || transaction.Type == WalletTransactionType.MarketSale))
            .Select(transaction => new { transaction.UserId, transaction.Type, transaction.AmountCents })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new AdminWithdrawalResponse(
                row.withdrawal.Id,
                row.withdrawal.UserId,
                row.PlayerName,
                row.Email,
                row.withdrawal.Status,
                row.withdrawal.AmountCents,
                row.withdrawal.PixKey,
                row.withdrawal.PixKeyType,
                balances.GetValueOrDefault(row.withdrawal.UserId),
                recent.Where(entry => entry.UserId == row.withdrawal.UserId && entry.Type == WalletTransactionType.Deposit).Sum(entry => entry.AmountCents),
                recent.Where(entry => entry.UserId == row.withdrawal.UserId && entry.Type == WalletTransactionType.MarketSale).Sum(entry => entry.AmountCents),
                row.withdrawal.FailureReason,
                AsUtc(row.withdrawal.CreatedAtUtc)))
            .ToArray();
    }

    /// <inheritdoc />
    public Task<ServiceResult<WalletWithdrawalResponse>> ApproveWithdrawalAsync(
        Guid withdrawalId,
        Guid adminUserId,
        string? endToEndId,
        CancellationToken cancellationToken) =>
        rules.IsManualPayout
            ? MarkPaidManuallyAsync(withdrawalId, adminUserId, endToEndId, cancellationToken)
            : StartPayoutAsync(withdrawalId, adminUserId, cancellationToken);

    /// <summary>
    /// Records a withdrawal paid by hand in the Woovi panel. The amount was already debited when it was requested,
    /// so no balance changes here; only the status, the reviewer and the optional Pix end-to-end id.
    /// </summary>
    private async Task<ServiceResult<WalletWithdrawalResponse>> MarkPaidManuallyAsync(
        Guid withdrawalId,
        Guid adminUserId,
        string? endToEndId,
        CancellationToken cancellationToken)
    {
        var reference = string.IsNullOrWhiteSpace(endToEndId) ? null : endToEndId.Trim();
        if (reference is { Length: > 64 })
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.ValidationFailed, "O código E2E do Pix tem no máximo 64 caracteres.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var withdrawal = await database.WalletWithdrawals.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Id == withdrawalId, cancellationToken);
        if (withdrawal is null)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.NotFound, "Saque não encontrado.");
        }

        // Conditional: two administrators clicking at once cannot both mark it, and a rejected one cannot be paid.
        var transitioned = await database.WalletWithdrawals
            .Where(entry => entry.Id == withdrawalId && entry.Status == WalletWithdrawalStatus.PendingApproval)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletWithdrawalStatus.Completed)
                    .SetProperty(entry => entry.ReviewedByUserId, adminUserId)
                    .SetProperty(entry => entry.ReviewedAtUtc, nowUtc)
                    .SetProperty(entry => entry.CompletedAtUtc, nowUtc)
                    .SetProperty(entry => entry.ProviderEndToEndId, reference)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (transitioned == 0)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.Conflict, "Este saque não está aguardando aprovação.");
        }

        Notify(withdrawal.UserId, "Saque concluído", $"O Pix de {StorePricing.FormatBrl(withdrawal.AmountCents)} foi enviado para sua chave.", nowUtc);
        await database.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Withdrawal {WithdrawalId} marked as paid manually by {AdminId}.", withdrawalId, adminUserId);
        return ServiceResult<WalletWithdrawalResponse>.Ok(await LoadWithdrawalResponseAsync(withdrawalId, cancellationToken));
    }

    /// <summary>How long a withdrawal may sit in Processing without a confirmed payment request.</summary>
    public static readonly TimeSpan StalledPayoutAfter = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<int> FlagStalledPayoutsAsync(CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stalledBefore = nowUtc - StalledPayoutAfter;
        var flagged = await database.WalletWithdrawals
            .Where(entry => entry.Status == WalletWithdrawalStatus.Processing
                && entry.PayoutRequestedAtUtc == null
                && entry.UpdatedAtUtc < stalledBefore)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletWithdrawalStatus.RequiresReview)
                    .SetProperty(entry => entry.FailureReason, "O pedido de pagamento pode não ter chegado à Woovi. Conferir no painel antes de qualquer ação.")
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (flagged > 0)
        {
            logger.LogWarning("{Count} withdrawal(s) stalled in Processing without a payment request were moved to review.", flagged);
        }

        return flagged;
    }

    /// <inheritdoc />
    public async Task<int> DispatchPendingWithdrawalsAsync(CancellationToken cancellationToken)
    {
        // Only when the Woovi panel is the approval step; otherwise pending withdrawals wait for an administrator.
        if (!rules.IsWooviPanelPayout || rules.WithdrawalsRequireApproval || !woovi.IsConfigured || !rules.WithdrawalsEnabled)
        {
            return 0;
        }

        var pendingIds = await database.WalletWithdrawals
            .AsNoTracking()
            .Where(withdrawal => withdrawal.Status == WalletWithdrawalStatus.PendingApproval)
            .OrderBy(withdrawal => withdrawal.CreatedAtUtc)
            .Select(withdrawal => withdrawal.Id)
            .Take(20)
            .ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var withdrawalId in pendingIds)
        {
            var result = await StartPayoutAsync(withdrawalId, reviewerUserId: null, cancellationToken);
            if (result.Status == ServiceResultStatus.Ok)
            {
                sent++;
            }
        }

        return sent;
    }

    /// <inheritdoc />
    public async Task<ServiceResult<WalletWithdrawalResponse>> RejectWithdrawalAsync(
        Guid withdrawalId,
        Guid adminUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var text = string.IsNullOrWhiteSpace(reason) ? "Saque não aprovado." : reason.Trim();
        var reversed = await ReverseWithdrawalAsync(
            withdrawalId,
            WalletWithdrawalStatus.Rejected,
            text.Length <= 500 ? text : text[..500],
            [WalletWithdrawalStatus.PendingApproval],
            adminUserId,
            cancellationToken);
        if (!reversed)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.Conflict, "Este saque não está aguardando aprovação.");
        }

        return ServiceResult<WalletWithdrawalResponse>.Ok(await LoadWithdrawalResponseAsync(withdrawalId, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<StoreCheckoutResultResponse>> PurchaseGamesAsync(
        Guid userId,
        IReadOnlyList<string> gameSlugs,
        CancellationToken cancellationToken)
    {
        var slugs = gameSlugs
            .Where(slug => !string.IsNullOrWhiteSpace(slug))
            .Select(slug => slug.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToArray();
        if (slugs.Length == 0)
        {
            return ServiceResult<StoreCheckoutResultResponse>.Fail(ServiceResultStatus.ValidationFailed, "Selecione ao menos um jogo.");
        }

        var games = await database.Games
            .AsNoTracking()
            .Where(game => slugs.Contains(game.Slug) && game.Status == GameStatus.Published)
            .Select(game => new
            {
                game.Id,
                game.Slug,
                game.Name,
                game.PriceCents,
                game.DiscountPercent,
                game.DiscountStartsAtUtc,
                game.DiscountEndsAtUtc
            })
            .ToListAsync(cancellationToken);
        if (games.Count != slugs.Length)
        {
            return ServiceResult<StoreCheckoutResultResponse>.Fail(
                ServiceResultStatus.NotFound,
                "Um ou mais jogos selecionados não foram encontrados no catálogo publicado.");
        }

        var gameIds = games.Select(game => game.Id).ToArray();
        var ownedIds = (await database.GameEntitlements
                .AsNoTracking()
                .Where(entitlement => entitlement.UserId == userId && gameIds.Contains(entitlement.GameId))
                .Select(entitlement => entitlement.GameId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var toBuy = games.Where(game => !ownedIds.Contains(game.Id)).OrderBy(game => game.Name, StringComparer.Ordinal).ToList();
        if (toBuy.Count == 0)
        {
            return ServiceResult<StoreCheckoutResultResponse>.Fail(ServiceResultStatus.Conflict, "Os jogos selecionados já estão na sua Biblioteca.");
        }

        var priceNowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var totalCents = toBuy.Sum(game => StorePricing.GetEffectivePriceCents(
            game.PriceCents,
            StorePricing.GetActiveDiscountPercent(game.DiscountPercent, game.DiscountStartsAtUtc, game.DiscountEndsAtUtc, priceNowUtc)));
        var names = string.Join(", ", toBuy.Select(game => game.Name));
        var purchaseId = Guid.NewGuid();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        await using (var transaction = await database.Database.BeginTransactionAsync(cancellationToken))
        {
            if (totalCents > 0)
            {
                var posted = await ledger.PostAsync(
                    new LedgerEntry(userId, WalletTransactionType.GamePurchase, -totalCents, $"Compra: {names}", $"game-purchase:{purchaseId}", "GamePurchase", purchaseId),
                    cancellationToken);
                if (posted.Status == LedgerPostStatus.InsufficientFunds)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return ServiceResult<StoreCheckoutResultResponse>.Fail(
                        ServiceResultStatus.InsufficientFunds,
                        $"Saldo insuficiente: o pedido custa {StorePricing.FormatBrl(totalCents)} e você tem {StorePricing.FormatBrl(posted.BalanceCents)}.");
                }
            }

            foreach (var game in toBuy)
            {
                database.GameEntitlements.Add(new GameEntitlement
                {
                    UserId = userId,
                    GameId = game.Id,
                    GrantType = WalletPurchaseGrantType,
                    GrantedAtUtc = nowUtc
                });
            }

            database.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                Type = NotificationType.System,
                Title = "Jogo liberado na Biblioteca",
                Body = Truncate($"{names} foi adicionado à sua conta e está pronto para jogar.", 500),
                ActionPath = "/biblioteca",
                CreatedAtUtc = nowUtc
            });

            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // A concurrent request granted one of these games first: undo the debit too.
                await transaction.RollbackAsync(CancellationToken.None);
                database.ChangeTracker.Clear();
                return ServiceResult<StoreCheckoutResultResponse>.Fail(ServiceResultStatus.Conflict, "Um dos jogos já foi adicionado à sua Biblioteca.");
            }

            var boughtIds = toBuy.Select(game => game.Id).ToArray();
            await database.WishlistItems
                .Where(item => item.UserId == userId && boughtIds.Contains(item.GameId))
                .ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // After commit: the tracker saves on its own and swallows its own conflicts.
        await PlatformAchievementTracker.TryIncrementAsync(database, userId, CollectorAchievementCode, toBuy.Count, nowUtc, CancellationToken.None);

        return ServiceResult<StoreCheckoutResultResponse>.Ok(new StoreCheckoutResultResponse(
            Succeeded: true,
            PaymentSkipped: false,
            TotalCents: totalCents,
            AcquiredSlugs: toBuy.Select(game => game.Slug).ToArray(),
            Message: $"Compra de {StorePricing.FormatBrl(totalCents)} concluída com o saldo da carteira. O jogo já está na sua Biblioteca."));
    }

    /// <inheritdoc />
    public async Task<int> ReconcileOpenDepositsAsync(CancellationToken cancellationToken)
    {
        if (!woovi.IsConfigured)
        {
            return 0;
        }

        var sinceUtc = timeProvider.GetUtcNow().UtcDateTime - ReconcileLookback;
        // Pending: still payable. Expired: may have been paid just before expiry while the webhook was lost.
        var candidates = await database.WalletDeposits
            .AsNoTracking()
            .Where(deposit => (deposit.Status == WalletDepositStatus.Pending || deposit.Status == WalletDepositStatus.Expired)
                && deposit.Provider == ProviderName
                && deposit.PixBrCode != null
                && deposit.CreatedAtUtc >= sinceUtc)
            .OrderByDescending(deposit => deposit.CreatedAtUtc)
            .Take(ReconcileBatchSize)
            .Select(deposit => new { deposit.Id, deposit.ProviderCorrelationId })
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0)
        {
            return 0;
        }

        // A deposit whose final state Woovi already reported (by webhook or by an earlier round) is never asked again.
        var finalKeys = candidates
            .SelectMany(candidate => new[] { CompletedKey(candidate.ProviderCorrelationId), ExpiredKey(candidate.ProviderCorrelationId) })
            .ToList();
        var settled = (await database.PaymentWebhookEvents
                .AsNoTracking()
                .Where(entry => finalKeys.Contains(entry.DeduplicationKey))
                .Select(entry => entry.DeduplicationKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var changed = 0;
        foreach (var candidate in candidates)
        {
            var correlationId = candidate.ProviderCorrelationId;
            if (settled.Contains(CompletedKey(correlationId)) || settled.Contains(ExpiredKey(correlationId)))
            {
                continue;
            }

            WooviChargeState? charge;
            try
            {
                charge = await wooviClient.GetChargeAsync(correlationId, cancellationToken);
            }
            catch (WooviApiException exception)
            {
                // Temporary failure: the next round (or the webhook) settles it.
                logger.LogWarning(exception, "Could not read Woovi charge for deposit {DepositId}.", candidate.Id);
                continue;
            }

            if (charge is null || !string.Equals(charge.CorrelationId, correlationId, StringComparison.Ordinal))
            {
                continue;
            }

            var eventType = charge.Status?.ToUpperInvariant() switch
            {
                "COMPLETED" => WooviWebhookEvent.ChargeCompleted,
                "EXPIRED" => WooviWebhookEvent.ChargeExpired,
                _ => null
            };
            if (eventType is null)
            {
                continue;
            }

            // Same path, keys and conditional updates as the webhook: whichever arrives first wins, the other is a duplicate.
            var result = await ProcessWooviWebhookAsync(
                new WooviWebhookEvent(
                    EventType: eventType,
                    Environment: null,
                    ChargeCorrelationId: correlationId,
                    ChargeStatus: charge.Status,
                    ChargeValueCents: charge.ValueCents,
                    PixValueCents: null,
                    TransactionId: charge.TransactionId,
                    RefundCorrelationId: null,
                    RefundValueCents: null,
                    PaymentCorrelationId: null,
                    PaymentValueCents: null,
                    FailureReason: null,
                    IsTestPing: false),
                cancellationToken);
            if (result.Outcome == WebhookProcessingOutcome.Processed)
            {
                logger.LogInformation(
                    "Deposit {DepositId} reconciled with Woovi ({ChargeStatus}): {Detail}.",
                    candidate.Id,
                    charge.Status,
                    result.Detail);
                if (result.Detail is "Credited" or "Expired" or "AmountMismatch")
                {
                    changed++;
                }
            }
        }

        return changed;
    }

    private static string CompletedKey(string correlationId) => $"woovi:deposit-completed:{correlationId}";

    private static string ExpiredKey(string correlationId) => $"woovi:deposit-expired:{correlationId}";

    /// <inheritdoc />
    public async Task<WebhookProcessingResult> ProcessWooviWebhookAsync(
        WooviWebhookEvent webhookEvent,
        CancellationToken cancellationToken)
    {
        if (webhookEvent.IsTestPing)
        {
            return new WebhookProcessingResult(WebhookProcessingOutcome.Ignored, "TestPing");
        }

        if (!string.IsNullOrEmpty(woovi.ExpectedEnvironment)
            && webhookEvent.Environment is { } environment
            && !string.Equals(environment, woovi.ExpectedEnvironment, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "Ignoring Woovi {EventType} from environment {Environment}; expected {ExpectedEnvironment}.",
                webhookEvent.EventType,
                environment,
                woovi.ExpectedEnvironment);
            return new WebhookProcessingResult(WebhookProcessingOutcome.Ignored, "OtherEnvironment");
        }

        var charge = webhookEvent.ChargeCorrelationId;
        var payment = webhookEvent.PaymentCorrelationId;
        return webhookEvent.EventType switch
        {
            WooviWebhookEvent.ChargeCompleted or WooviWebhookEvent.ChargeCompletedNotSameCustomer when charge is not null =>
                await ProcessOnceAsync(webhookEvent, $"deposit-completed:{charge}", ApplyDepositCompletedAsync, cancellationToken),
            WooviWebhookEvent.ChargeExpired when charge is not null =>
                await ProcessOnceAsync(webhookEvent, $"deposit-expired:{charge}", ApplyDepositExpiredAsync, cancellationToken),
            WooviWebhookEvent.RefundSentConfirmed or WooviWebhookEvent.LegacyRefundReceived when charge is not null =>
                await ProcessOnceAsync(
                    webhookEvent,
                    $"deposit-refund:{webhookEvent.RefundCorrelationId ?? webhookEvent.TransactionId ?? charge}",
                    ApplyDepositRefundAsync,
                    cancellationToken),
            WooviWebhookEvent.MovementConfirmed when payment is not null =>
                await ProcessOnceAsync(webhookEvent, $"payout-confirmed:{payment}", ApplyPayoutConfirmedAsync, cancellationToken),
            WooviWebhookEvent.MovementFailed or WooviWebhookEvent.MovementRemoved when payment is not null =>
                await ProcessOnceAsync(webhookEvent, $"payout-failed:{payment}", ApplyPayoutFailedAsync, cancellationToken),
            _ => new WebhookProcessingResult(WebhookProcessingOutcome.Ignored, "UnhandledEvent")
        };
    }

    private async Task<WebhookProcessingResult> ProcessOnceAsync(
        WooviWebhookEvent webhookEvent,
        string key,
        Func<WooviWebhookEvent, DateTime, CancellationToken, Task<(string Outcome, Guid? ReferenceId)>> apply,
        CancellationToken cancellationToken)
    {
        var deduplicationKey = $"woovi:{key}";
        if (deduplicationKey.Length > 191)
        {
            deduplicationKey = deduplicationKey[..191];
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Claim the event first: a concurrent or retried delivery fails on the unique key and changes nothing.
        var record = new PaymentWebhookEvent
        {
            Provider = ProviderName,
            EventType = webhookEvent.EventType,
            DeduplicationKey = deduplicationKey,
            Environment = webhookEvent.Environment,
            Outcome = "Processing",
            ProcessedAtUtc = nowUtc
        };
        database.PaymentWebhookEvents.Add(record);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            if (await database.PaymentWebhookEvents.AsNoTracking().AnyAsync(entry => entry.DeduplicationKey == deduplicationKey, CancellationToken.None))
            {
                return new WebhookProcessingResult(WebhookProcessingOutcome.Duplicate, deduplicationKey);
            }

            throw;
        }

        var (outcome, referenceId) = await apply(webhookEvent, nowUtc, cancellationToken);
        record.Outcome = outcome;
        record.ReferenceId = referenceId;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Woovi {EventType} for {ReferenceId}: {Outcome}.", webhookEvent.EventType, referenceId, outcome);
        return new WebhookProcessingResult(WebhookProcessingOutcome.Processed, outcome);
    }

    private async Task<(string, Guid?)> ApplyDepositCompletedAsync(WooviWebhookEvent webhookEvent, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var deposit = await FindDepositAsync(webhookEvent.ChargeCorrelationId!, cancellationToken);
        if (deposit is null)
        {
            return ("UnknownDeposit", null);
        }

        if (webhookEvent.ChargeStatus is { } status && !string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
        {
            return ("UnexpectedChargeStatus", deposit.Id);
        }

        var paidCents = webhookEvent.PixValueCents ?? webhookEvent.ChargeValueCents;
        var unpaid = new[] { WalletDepositStatus.Pending, WalletDepositStatus.Expired, WalletDepositStatus.Failed };
        if (paidCents != deposit.AmountCents)
        {
            var reason = $"Valor pago ({paidCents?.ToString() ?? "não informado"} centavos) difere da recarga ({deposit.AmountCents} centavos). Nenhum saldo foi creditado.";
            await database.WalletDeposits
                .Where(entry => entry.Id == deposit.Id && unpaid.Contains(entry.Status))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(entry => entry.Status, WalletDepositStatus.RequiresReview)
                        .SetProperty(entry => entry.ReviewReason, reason)
                        .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                    cancellationToken);
            logger.LogError("Deposit {DepositId} requires review: {Reason}", deposit.Id, reason);
            return ("AmountMismatch", deposit.Id);
        }

        // Only the transaction that moves the deposit out of an unpaid state may credit the balance.
        var transitioned = await database.WalletDeposits
            .Where(entry => entry.Id == deposit.Id && unpaid.Contains(entry.Status))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletDepositStatus.Completed)
                    .SetProperty(entry => entry.CompletedAtUtc, nowUtc)
                    .SetProperty(entry => entry.ProviderTransactionId, webhookEvent.TransactionId)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (transitioned == 0)
        {
            return ("AlreadyFinal", deposit.Id);
        }

        await ledger.PostAsync(
            new LedgerEntry(deposit.UserId, WalletTransactionType.Deposit, deposit.AmountCents, "Recarga via Pix", $"deposit:{deposit.Id}", "Deposit", deposit.Id),
            cancellationToken);
        Notify(deposit.UserId, "Recarga confirmada", $"{StorePricing.FormatBrl(deposit.AmountCents)} foram adicionados à sua carteira.", nowUtc);
        return ("Credited", deposit.Id);
    }

    private async Task<(string, Guid?)> ApplyDepositExpiredAsync(WooviWebhookEvent webhookEvent, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var deposit = await FindDepositAsync(webhookEvent.ChargeCorrelationId!, cancellationToken);
        if (deposit is null)
        {
            return ("UnknownDeposit", null);
        }

        var transitioned = await database.WalletDeposits
            .Where(entry => entry.Id == deposit.Id && entry.Status == WalletDepositStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletDepositStatus.Expired)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        return (transitioned == 0 ? "AlreadyFinal" : "Expired", deposit.Id);
    }

    private async Task<(string, Guid?)> ApplyDepositRefundAsync(WooviWebhookEvent webhookEvent, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var deposit = await FindDepositAsync(webhookEvent.ChargeCorrelationId!, cancellationToken);
        if (deposit is null)
        {
            return ("UnknownDeposit", null);
        }

        if (deposit.Status != WalletDepositStatus.Completed)
        {
            return ($"NotRefundable:{deposit.Status}", deposit.Id);
        }

        var refunded = webhookEvent.RefundValueCents;
        string? reviewReason = null;
        if (refunded is null || refunded < deposit.AmountCents)
        {
            reviewReason = refunded is null
                ? "Reembolso recebido sem valor legível no webhook. Conferir no painel da Woovi."
                : $"Reembolso parcial de {refunded} centavos (recarga: {deposit.AmountCents}). Ajustar o saldo manualmente.";
        }
        else
        {
            var posted = await ledger.PostAsync(
                new LedgerEntry(deposit.UserId, WalletTransactionType.DepositRefund, -deposit.AmountCents, "Recarga reembolsada", $"deposit-refund:{deposit.Id}", "Deposit", deposit.Id),
                cancellationToken);
            if (posted.Status == LedgerPostStatus.InsufficientFunds)
            {
                reviewReason = "Recarga reembolsada, mas o saldo já foi usado. Decidir como recuperar o valor.";
            }
        }

        if (reviewReason is not null)
        {
            await SetDepositReviewAsync(deposit.Id, reviewReason, nowUtc, cancellationToken);
            logger.LogError("Deposit {DepositId} requires review: {Reason}", deposit.Id, reviewReason);
            return ("RefundNeedsReview", deposit.Id);
        }

        await database.WalletDeposits
            .Where(entry => entry.Id == deposit.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletDepositStatus.Refunded)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        Notify(deposit.UserId, "Recarga reembolsada", $"A recarga de {StorePricing.FormatBrl(deposit.AmountCents)} foi devolvida e saiu do seu saldo.", nowUtc);
        return ("Refunded", deposit.Id);
    }

    private async Task<(string, Guid?)> ApplyPayoutConfirmedAsync(WooviWebhookEvent webhookEvent, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var withdrawal = await FindWithdrawalAsync(webhookEvent.PaymentCorrelationId!, cancellationToken);
        if (withdrawal is null)
        {
            return ("UnknownWithdrawal", null);
        }

        var open = new[] { WalletWithdrawalStatus.Processing, WalletWithdrawalStatus.RequiresReview };
        if (webhookEvent.PaymentValueCents is { } value && value != withdrawal.AmountCents)
        {
            var reason = $"Woovi confirmou {value} centavos para um saque de {withdrawal.AmountCents}. Conferir no painel.";
            await database.WalletWithdrawals
                .Where(entry => entry.Id == withdrawal.Id && open.Contains(entry.Status))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(entry => entry.Status, WalletWithdrawalStatus.RequiresReview)
                        .SetProperty(entry => entry.FailureReason, reason)
                        .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                    cancellationToken);
            logger.LogError("Withdrawal {WithdrawalId} requires review: {Reason}", withdrawal.Id, reason);
            return ("AmountMismatch", withdrawal.Id);
        }

        var transitioned = await database.WalletWithdrawals
            .Where(entry => entry.Id == withdrawal.Id && open.Contains(entry.Status))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletWithdrawalStatus.Completed)
                    .SetProperty(entry => entry.ProviderEndToEndId, webhookEvent.TransactionId)
                    .SetProperty(entry => entry.CompletedAtUtc, nowUtc)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (transitioned == 0)
        {
            return ("AlreadyFinal", withdrawal.Id);
        }

        Notify(withdrawal.UserId, "Saque concluído", $"O Pix de {StorePricing.FormatBrl(withdrawal.AmountCents)} foi enviado para sua chave.", nowUtc);
        return ("Completed", withdrawal.Id);
    }

    private async Task<(string, Guid?)> ApplyPayoutFailedAsync(WooviWebhookEvent webhookEvent, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var withdrawal = await FindWithdrawalAsync(webhookEvent.PaymentCorrelationId!, cancellationToken);
        if (withdrawal is null)
        {
            return ("UnknownWithdrawal", null);
        }

        // Woovi may report a failure even after a confirmation ("confirmed payment fails during bank processing").
        var reverted = await ReverseInCurrentTransactionAsync(
            withdrawal,
            WalletWithdrawalStatus.Failed,
            webhookEvent.FailureReason ?? "O banco não concluiu o Pix.",
            [WalletWithdrawalStatus.Processing, WalletWithdrawalStatus.RequiresReview, WalletWithdrawalStatus.Completed],
            reviewerUserId: null,
            nowUtc,
            cancellationToken);
        return (reverted ? "Reversed" : "AlreadyFinal", withdrawal.Id);
    }

    /// <summary>
    /// Moves a pending withdrawal to Processing and asks Woovi to pay it. Refused requests are reversed;
    /// requests with unknown outcome (timeout) go to review without reversal, to avoid paying twice.
    /// </summary>
    private async Task<ServiceResult<WalletWithdrawalResponse>> StartPayoutAsync(
        Guid withdrawalId,
        Guid? reviewerUserId,
        CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var transitioned = await database.WalletWithdrawals
            .Where(entry => entry.Id == withdrawalId && entry.Status == WalletWithdrawalStatus.PendingApproval)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletWithdrawalStatus.Processing)
                    .SetProperty(entry => entry.ReviewedByUserId, reviewerUserId)
                    .SetProperty(entry => entry.ReviewedAtUtc, reviewerUserId == null ? null : nowUtc)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (transitioned == 0)
        {
            return ServiceResult<WalletWithdrawalResponse>.Fail(ServiceResultStatus.Conflict, "Este saque não está aguardando aprovação.");
        }

        // From here on the withdrawal is in Processing: finish even if the caller goes away, or it would stay
        // debited with no payment request behind it.
        var withdrawal = await database.WalletWithdrawals.AsNoTracking().SingleAsync(entry => entry.Id == withdrawalId, CancellationToken.None);
        try
        {
            await wooviClient.CreatePaymentAsync(
                new WooviCreatePaymentRequest(
                    withdrawal.ProviderCorrelationId,
                    withdrawal.AmountCents,
                    withdrawal.PixKey,
                    withdrawal.PixKeyType,
                    "Saque da carteira",
                    // WooviPanel: the payment waits for a person to approve it in the Woovi panel.
                    AutoApprove: !rules.IsWooviPanelPayout),
                CancellationToken.None);
        }
        catch (WooviApiException exception) when (exception.IsDefiniteRejection)
        {
            logger.LogWarning(exception, "Woovi refused payout for withdrawal {WithdrawalId}.", withdrawalId);
            await ReverseWithdrawalAsync(
                withdrawalId,
                WalletWithdrawalStatus.Failed,
                "A Woovi recusou o pagamento. O valor voltou para a carteira.",
                [WalletWithdrawalStatus.Processing],
                reviewerUserId,
                CancellationToken.None);
            return ServiceResult<WalletWithdrawalResponse>.Fail(
                ServiceResultStatus.ProviderError,
                WithDiagnostic("A Woovi recusou o pagamento; o valor voltou para a carteira do jogador.", exception));
        }
        catch (WooviApiException exception)
        {
            logger.LogError(exception, "Payout outcome unknown for withdrawal {WithdrawalId}.", withdrawalId);
            await database.WalletWithdrawals
                .Where(entry => entry.Id == withdrawalId && entry.Status == WalletWithdrawalStatus.Processing)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(entry => entry.Status, WalletWithdrawalStatus.RequiresReview)
                        .SetProperty(entry => entry.FailureReason, "Sem resposta da Woovi. Conferir no painel antes de qualquer ação; o webhook ainda pode concluir o saque.")
                        .SetProperty(entry => entry.UpdatedAtUtc, timeProvider.GetUtcNow().UtcDateTime),
                    CancellationToken.None);
            return ServiceResult<WalletWithdrawalResponse>.Fail(
                ServiceResultStatus.ProviderError,
                WithDiagnostic("Sem resposta da Woovi. O saque ficou em revisão; confira no painel antes de tentar de novo.", exception));
        }

        await database.WalletWithdrawals
            .Where(entry => entry.Id == withdrawalId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.PayoutRequestedAtUtc, timeProvider.GetUtcNow().UtcDateTime), CancellationToken.None);
        logger.LogInformation("Payout sent for withdrawal {WithdrawalId}.", withdrawalId);
        return ServiceResult<WalletWithdrawalResponse>.Ok(await LoadWithdrawalResponseAsync(withdrawalId, CancellationToken.None));
    }

    private async Task<bool> ReverseWithdrawalAsync(
        Guid withdrawalId,
        WalletWithdrawalStatus finalStatus,
        string reason,
        WalletWithdrawalStatus[] allowedFrom,
        Guid? reviewerUserId,
        CancellationToken cancellationToken)
    {
        var withdrawal = await database.WalletWithdrawals.AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == withdrawalId, cancellationToken);
        if (withdrawal is null)
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var reverted = await ReverseInCurrentTransactionAsync(
            withdrawal, finalStatus, reason, allowedFrom, reviewerUserId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return reverted;
    }

    private async Task<bool> ReverseInCurrentTransactionAsync(
        WalletWithdrawal withdrawal,
        WalletWithdrawalStatus finalStatus,
        string reason,
        WalletWithdrawalStatus[] allowedFrom,
        Guid? reviewerUserId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var text = reason.Length <= 500 ? reason : reason[..500];
        var transitioned = await database.WalletWithdrawals
            .Where(entry => entry.Id == withdrawal.Id && allowedFrom.Contains(entry.Status))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, finalStatus)
                    .SetProperty(entry => entry.FailureReason, text)
                    .SetProperty(entry => entry.ReviewedByUserId, entry => reviewerUserId ?? entry.ReviewedByUserId)
                    .SetProperty(entry => entry.ReviewedAtUtc, entry => reviewerUserId == null ? entry.ReviewedAtUtc : nowUtc)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (transitioned == 0)
        {
            return false;
        }

        await ledger.PostAsync(
            new LedgerEntry(
                withdrawal.UserId,
                WalletTransactionType.WithdrawalReversal,
                withdrawal.AmountCents,
                finalStatus == WalletWithdrawalStatus.Rejected ? "Saque não aprovado (valor devolvido)" : "Saque não concluído (valor devolvido)",
                $"withdrawal-reversal:{withdrawal.Id}",
                "Withdrawal",
                withdrawal.Id),
            cancellationToken);
        Notify(
            withdrawal.UserId,
            finalStatus == WalletWithdrawalStatus.Rejected ? "Saque não aprovado" : "Saque não concluído",
            $"{StorePricing.FormatBrl(withdrawal.AmountCents)} voltaram para a sua carteira. Motivo: {text}",
            nowUtc);
        return true;
    }

    private async Task SetDepositReviewAsync(Guid depositId, string reason, DateTime nowUtc, CancellationToken cancellationToken) =>
        await database.WalletDeposits
            .Where(entry => entry.Id == depositId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, WalletDepositStatus.RequiresReview)
                    .SetProperty(entry => entry.ReviewReason, reason)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);

    private Task<WalletDeposit?> FindDepositAsync(string correlationId, CancellationToken cancellationToken) =>
        database.WalletDeposits
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.ProviderCorrelationId == correlationId && entry.Provider == ProviderName, cancellationToken);

    private Task<WalletWithdrawal?> FindWithdrawalAsync(string correlationId, CancellationToken cancellationToken) =>
        database.WalletWithdrawals
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.ProviderCorrelationId == correlationId && entry.Provider == ProviderName, cancellationToken);

    private async Task<WalletWithdrawalResponse> LoadWithdrawalResponseAsync(Guid withdrawalId, CancellationToken cancellationToken) =>
        ToResponse(await database.WalletWithdrawals.AsNoTracking().SingleAsync(entry => entry.Id == withdrawalId, cancellationToken));

    private void Notify(Guid userId, string title, string body, DateTime nowUtc) =>
        database.UserNotifications.Add(new UserNotification
        {
            UserId = userId,
            Type = NotificationType.Wallet,
            Title = title,
            Body = Truncate(body, 500),
            ActionPath = "/carteira",
            CreatedAtUtc = nowUtc
        });

    private static WalletDepositResponse ToResponse(WalletDeposit deposit, DateTime nowUtc)
    {
        // A pending charge past its expiry is shown as expired even before it is persisted as such.
        var status = deposit.Status == WalletDepositStatus.Pending && deposit.ExpiresAtUtc <= nowUtc
            ? WalletDepositStatus.Expired
            : deposit.Status;
        var pix = status == WalletDepositStatus.Pending && deposit.PixBrCode is { } brCode
            ? new PixChargeResponse(brCode, deposit.PixQrCodeImageUrl, deposit.PaymentLinkUrl)
            : null;
        return new WalletDepositResponse(
            deposit.Id,
            status,
            deposit.AmountCents,
            AsUtc(deposit.CreatedAtUtc),
            deposit.ExpiresAtUtc is { } expires ? AsUtc(expires) : null,
            deposit.CompletedAtUtc is { } completed ? AsUtc(completed) : null,
            pix);
    }

    private static WalletWithdrawalResponse ToResponse(WalletWithdrawal withdrawal) =>
        new(
            withdrawal.Id,
            withdrawal.Status,
            withdrawal.AmountCents,
            PixKey.Mask(withdrawal.PixKeyType, withdrawal.PixKey),
            withdrawal.PixKeyType,
            withdrawal.FailureReason,
            AsUtc(withdrawal.CreatedAtUtc),
            withdrawal.CompletedAtUtc is { } completed ? AsUtc(completed) : null);

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];
}
