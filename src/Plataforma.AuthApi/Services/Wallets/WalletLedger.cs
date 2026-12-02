using Microsoft.EntityFrameworkCore;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// One balance movement to post.
/// </summary>
/// <param name="UserId">Wallet owner.</param>
/// <param name="Type">Kind of movement.</param>
/// <param name="AmountCents">Signed amount: positive credits, negative debits.</param>
/// <param name="Description">Statement text.</param>
/// <param name="IdempotencyKey">Unique per business event (e.g. <c>deposit:{id}</c>).</param>
/// <param name="ReferenceType">What the movement refers to.</param>
/// <param name="ReferenceId">Id of the referenced record.</param>
/// <param name="FeeCents">Platform fee withheld (market sales).</param>
public sealed record LedgerEntry(
    Guid UserId,
    WalletTransactionType Type,
    long AmountCents,
    string Description,
    string IdempotencyKey,
    string? ReferenceType = null,
    Guid? ReferenceId = null,
    long FeeCents = 0);

/// <summary>Outcome of posting a ledger entry.</summary>
public enum LedgerPostStatus
{
    /// <summary>The balance changed and the statement line was written.</summary>
    Applied,

    /// <summary>An entry with the same idempotency key already exists; nothing changed.</summary>
    AlreadyApplied,

    /// <summary>The debit would make the balance negative; nothing changed.</summary>
    InsufficientFunds
}

/// <summary>Result of posting a ledger entry.</summary>
public sealed record LedgerPostResult(LedgerPostStatus Status, long BalanceCents);

/// <summary>
/// The only component allowed to change wallet balances.
/// </summary>
/// <remarks>
/// Must run inside a database transaction opened by the caller, so the balance change, the statement line and the
/// caller's own changes (granted game, moved item...) commit or roll back together.
/// </remarks>
public sealed class WalletLedger(PlatformDbContext database, TimeProvider timeProvider)
{
    /// <summary>
    /// Posts a credit or debit. Debits never take the balance below zero.
    /// </summary>
    public async Task<LedgerPostResult> PostAsync(LedgerEntry entry, CancellationToken cancellationToken)
    {
        if (database.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Wallet ledger entries must be posted inside a database transaction.");
        }

        if (entry.AmountCents == 0)
        {
            throw new ArgumentException("A ledger entry must move a non-zero amount.", nameof(entry));
        }

        await EnsureWalletAsync(entry.UserId, cancellationToken);

        if (await database.WalletTransactions.AnyAsync(
                transaction => transaction.IdempotencyKey == entry.IdempotencyKey,
                cancellationToken))
        {
            return new LedgerPostResult(LedgerPostStatus.AlreadyApplied, await ReadBalanceAsync(entry.UserId, cancellationToken));
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var amount = entry.AmountCents;
        var debit = -amount;

        // Single conditional UPDATE: concurrent debits cannot both pass the balance check.
        var updated = await database.Wallets
            .Where(wallet => wallet.UserId == entry.UserId && (amount > 0 || wallet.BalanceCents >= debit))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(wallet => wallet.BalanceCents, wallet => wallet.BalanceCents + amount)
                    .SetProperty(wallet => wallet.UpdatedAtUtc, nowUtc),
                cancellationToken);
        if (updated == 0)
        {
            return new LedgerPostResult(LedgerPostStatus.InsufficientFunds, await ReadBalanceAsync(entry.UserId, cancellationToken));
        }

        var balance = await ReadBalanceAsync(entry.UserId, cancellationToken);
        database.WalletTransactions.Add(new WalletTransaction
        {
            UserId = entry.UserId,
            Type = entry.Type,
            AmountCents = entry.AmountCents,
            BalanceAfterCents = balance,
            FeeCents = entry.FeeCents,
            Description = entry.Description.Length <= 200 ? entry.Description : entry.Description[..200],
            ReferenceType = entry.ReferenceType,
            ReferenceId = entry.ReferenceId,
            IdempotencyKey = entry.IdempotencyKey,
            CreatedAtUtc = nowUtc
        });
        await database.SaveChangesAsync(cancellationToken);

        return new LedgerPostResult(LedgerPostStatus.Applied, balance);
    }

    /// <summary>
    /// Reads the current balance; zero when the player has no wallet yet.
    /// </summary>
    public async Task<long> ReadBalanceAsync(Guid userId, CancellationToken cancellationToken) =>
        await database.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (long?)wallet.BalanceCents)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;

    private async Task EnsureWalletAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await database.Wallets.AnyAsync(wallet => wallet.UserId == userId, cancellationToken))
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var wallet = new Wallet { UserId = userId, BalanceCents = 0, CreatedAtUtc = nowUtc, UpdatedAtUtc = nowUtc };
        var entry = database.Wallets.Add(wallet);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another request created it concurrently; that row is the one we use.
            entry.State = EntityState.Detached;
            if (!await database.Wallets.AnyAsync(existing => existing.UserId == userId, cancellationToken))
            {
                throw;
            }
        }
        finally
        {
            if (entry.State != EntityState.Detached)
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}
