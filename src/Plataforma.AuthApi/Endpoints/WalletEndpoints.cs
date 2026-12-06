using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;
using static Plataforma.AuthApi.Endpoints.WalletEndpointHelpers;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Maps the wallet (balance, statement, Pix top-ups and withdrawals), withdrawal review and the Woovi webhook.
/// </summary>
public static class WalletEndpoints
{
    private const int MaxWebhookBodyBytes = 256 * 1024;

    /// <summary>
    /// Adds the wallet endpoints to the application.
    /// </summary>
    public static IEndpointRouteBuilder MapWalletEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var wallet = endpoints.MapGroup("/api/wallet")
            .WithTags("Wallet")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        wallet.MapGet("", GetSummaryAsync)
            .WithName("GetWallet")
            .WithSummary("Get the balance, inventory value and wallet limits")
            .Produces<WalletSummaryResponse>();
        wallet.MapGet("/transactions", ListTransactionsAsync)
            .WithName("ListWalletTransactions")
            .WithSummary("List the wallet statement, newest first (cursor: before)")
            .Produces<IReadOnlyList<WalletTransactionResponse>>();
        wallet.MapPost("/deposits", CreateDepositAsync)
            .WithName("CreateWalletDeposit")
            .WithSummary("Create a Pix charge to top up the wallet")
            .Produces<WalletDepositResponse>(StatusCodes.Status201Created)
            .Produces<WalletDepositResponse>();
        wallet.MapGet("/deposits/{depositId:guid}", GetDepositAsync)
            .WithName("GetWalletDeposit")
            .WithSummary("Get a top-up, including Pix data while awaiting payment")
            .Produces<WalletDepositResponse>();
        wallet.MapPost("/withdrawals", RequestWithdrawalAsync)
            .WithName("CreateWalletWithdrawal")
            .WithSummary("Reserve balance and request a withdrawal to a Pix key")
            .WithDescription("With `Wallet:WithdrawalsRequireTwoFactor` on (default), the account needs 2FA enabled (403 with `twoFactorSetupRequired`) and the body needs a current `twoFactorCode` (400 with `twoFactorCodeInvalid`). Wrong codes count toward the account lockout.")
            .Produces<WalletWithdrawalResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        wallet.MapGet("/withdrawals", ListWithdrawalsAsync)
            .WithName("ListWalletWithdrawals")
            .WithSummary("List the player's withdrawals")
            .Produces<IReadOnlyList<WalletWithdrawalResponse>>();

        var admin = endpoints.MapGroup("/api/admin/wallet")
            .WithTags("Admin")
            .RequireAuthorization()
            .RequireRateLimiting("standard");
        admin.MapGet("/withdrawals", ListWithdrawalsForReviewAsync)
            .WithName("AdminListWithdrawals")
            .WithSummary("List withdrawals by status with fraud-review context (Admin role)")
            .Produces<IReadOnlyList<AdminWithdrawalResponse>>();
        admin.MapPost("/withdrawals/{withdrawalId:guid}/approve", ApproveWithdrawalAsync)
            .WithName("AdminApproveWithdrawal")
            .WithSummary("Approve a withdrawal: Manual mode marks it paid (optional endToEndId); Woovi mode sends the Pix (Admin role)")
            .Produces<WalletWithdrawalResponse>();
        admin.MapPost("/withdrawals/{withdrawalId:guid}/reject", RejectWithdrawalAsync)
            .WithName("AdminRejectWithdrawal")
            .WithSummary("Reject a withdrawal and return the amount to the wallet (Admin role)")
            .Produces<WalletWithdrawalResponse>();

        // Called by Woovi, not by players: no user authentication, but every request must carry a valid signature.
        endpoints.MapPost("/api/payments/woovi/webhook", HandleWooviWebhookAsync)
            .WithTags("Payments")
            .WithName("WooviWebhook")
            .WithSummary("Receive signed Woovi events (top-ups, refunds and payouts)")
            .AllowAnonymous();

        return endpoints;
    }

    private static async Task<IResult> GetSummaryAsync(ClaimsPrincipal principal, IWalletService wallets, CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? TypedResults.Ok(await wallets.GetSummaryAsync(userId, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> ListTransactionsAsync(
        ClaimsPrincipal principal,
        IWalletService wallets,
        CancellationToken cancellationToken,
        int limit = 30,
        DateTimeOffset? before = null) =>
        TryGetUserId(principal) is { } userId
            ? TypedResults.Ok(await wallets.ListTransactionsAsync(userId, limit, before, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> CreateDepositAsync(
        CreateDepositRequest? request,
        ClaimsPrincipal principal,
        IWalletService wallets,
        CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? ToHttpResult(await wallets.CreateDepositAsync(userId, request?.AmountCents ?? 0, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> GetDepositAsync(
        Guid depositId,
        ClaimsPrincipal principal,
        IWalletService wallets,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var deposit = await wallets.GetDepositAsync(userId, depositId, cancellationToken);
        return deposit is null
            ? TypedResults.Problem(detail: "Recarga não encontrada.", statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Ok(deposit);
    }

    private static async Task<IResult> RequestWithdrawalAsync(
        CreateWithdrawalRequest? request,
        ClaimsPrincipal principal,
        IWalletService wallets,
        UserManager<ApplicationUser> userManager,
        AuthenticatorCodeGuard codeGuard,
        IOptions<WalletOptions> walletOptions,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (walletOptions.Value.WithdrawalsRequireTwoFactor)
        {
            var user = await userManager.FindByIdAsync(userId.ToString("D"));
            if (user is null || user.DeactivatedAtUtc is not null)
            {
                return TypedResults.Unauthorized();
            }

            // Money only leaves the wallet with the second factor: a stolen password is not enough.
            if (!await userManager.GetTwoFactorEnabledAsync(user))
            {
                return Results.Problem(
                    title: "Ative a autenticação em 2 etapas (2FA) no seu perfil para sacar.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["twoFactorSetupRequired"] = true });
            }

            if (await userManager.IsLockedOutAsync(user))
            {
                return Results.Problem(
                    title: "Muitas tentativas. Tente novamente em alguns minutos.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var codeCheck = await codeGuard.VerifyAndConsumeAsync(user, request?.TwoFactorCode);
            if (codeCheck == AuthenticatorCodeCheck.AlreadyUsed)
            {
                // The right code, sent again (double click, or a replay): one code confirms one withdrawal.
                return Results.Problem(
                    title: "Este código já foi usado. Aguarde o próximo código do aplicativo autenticador.",
                    statusCode: StatusCodes.Status400BadRequest,
                    extensions: new Dictionary<string, object?> { ["twoFactorCodeInvalid"] = true, ["twoFactorCodeAlreadyUsed"] = true });
            }

            if (codeCheck != AuthenticatorCodeCheck.Valid)
            {
                // Same lockout as wrong passwords and login codes (5 attempts, 15 minutes).
                await userManager.AccessFailedAsync(user);
                return Results.Problem(
                    title: "Código da autenticação em 2 etapas inválido.",
                    statusCode: StatusCodes.Status400BadRequest,
                    extensions: new Dictionary<string, object?> { ["twoFactorCodeInvalid"] = true });
            }

            await userManager.ResetAccessFailedCountAsync(user);
        }

        return ToHttpResult(await wallets.RequestWithdrawalAsync(
            userId, request?.AmountCents ?? 0, request?.PixKey, request?.PixKeyType, cancellationToken));
    }

    private static async Task<IResult> ListWithdrawalsAsync(ClaimsPrincipal principal, IWalletService wallets, CancellationToken cancellationToken) =>
        TryGetUserId(principal) is { } userId
            ? TypedResults.Ok(await wallets.ListWithdrawalsAsync(userId, cancellationToken))
            : TypedResults.Unauthorized();

    private static async Task<IResult> ListWithdrawalsForReviewAsync(
        ClaimsPrincipal principal,
        PlatformDbContext database,
        IWalletService wallets,
        CancellationToken cancellationToken,
        WalletWithdrawalStatus status = WalletWithdrawalStatus.PendingApproval)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        return await IsAdminAsync(database, userId, cancellationToken)
            ? TypedResults.Ok(await wallets.ListWithdrawalsForReviewAsync(status, cancellationToken))
            : TypedResults.Forbid();
    }

    private static async Task<IResult> ApproveWithdrawalAsync(
        Guid withdrawalId,
        ApproveWithdrawalRequest? request,
        ClaimsPrincipal principal,
        PlatformDbContext database,
        IWalletService wallets,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        return await IsAdminAsync(database, userId, cancellationToken)
            ? ToHttpResult(await wallets.ApproveWithdrawalAsync(withdrawalId, userId, request?.EndToEndId, cancellationToken))
            : TypedResults.Forbid();
    }

    private static async Task<IResult> RejectWithdrawalAsync(
        Guid withdrawalId,
        RejectWithdrawalRequest? request,
        ClaimsPrincipal principal,
        PlatformDbContext database,
        IWalletService wallets,
        CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        return await IsAdminAsync(database, userId, cancellationToken)
            ? ToHttpResult(await wallets.RejectWithdrawalAsync(withdrawalId, userId, request?.Reason, cancellationToken))
            : TypedResults.Forbid();
    }

    private static async Task<IResult> HandleWooviWebhookAsync(
        HttpRequest request,
        IOptions<WooviOptions> options,
        IWooviWebhookSignatureVerifier verifier,
        IWalletService wallets,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("Plataforma.AuthApi.Payments.WooviWebhook");
        if (!options.Value.IsConfigured)
        {
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var body = await ReadBodyAsync(request, cancellationToken);
        if (body is null)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var signature = request.Headers[WooviWebhookSignatureVerifier.SignatureHeaderName].ToString();
        var signatureStatus = await verifier.VerifyAsync(body, signature, cancellationToken);
        if (signatureStatus == WebhookSignatureStatus.KeysUnavailable)
        {
            // Woovi retries non-2xx deliveries, so a temporary key outage loses nothing.
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var webhookEvent = WooviWebhookEvent.Parse(body);
        if (signatureStatus != WebhookSignatureStatus.Valid)
        {
            // The registration ping carries no payment data, so answering it unsigned is harmless.
            if (webhookEvent?.IsTestPing == true)
            {
                logger.LogInformation("Accepted Woovi webhook registration test ({SignatureStatus}).", signatureStatus);
                return TypedResults.Ok();
            }

            logger.LogWarning(
                "Rejected Woovi webhook from {RemoteIp}: signature {SignatureStatus}.",
                request.HttpContext.Connection.RemoteIpAddress,
                signatureStatus);
            return TypedResults.Unauthorized();
        }

        if (webhookEvent is null)
        {
            logger.LogWarning("Rejected a signed Woovi webhook with an unreadable body.");
            return TypedResults.BadRequest();
        }

        var result = await wallets.ProcessWooviWebhookAsync(webhookEvent, cancellationToken);
        logger.LogInformation("Woovi webhook {EventType}: {Outcome} ({Detail}).", webhookEvent.EventType, result.Outcome, result.Detail);
        return TypedResults.Ok();
    }

    /// <summary>
    /// Reads the raw body bytes, which are what the signature covers. Returns <c>null</c> when too large.
    /// </summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxWebhookBodyBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxWebhookBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
