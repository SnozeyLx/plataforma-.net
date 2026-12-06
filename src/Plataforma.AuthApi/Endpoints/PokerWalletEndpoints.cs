using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Services;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>Maps authenticated and internal Poker Party wallet operations.</summary>
public static class PokerWalletEndpoints
{
    public const string InternalWalletHeader = "X-Internal-Wallet-Key";

    public static IEndpointRouteBuilder MapPokerWalletEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/games/poker-party/wallet")
            .WithTags("Poker Party Wallet")
            .RequireAuthorization();

        group.MapGet("/", GetAsync)
            .WithName("GetPokerPartyWallet")
            .WithSummary("Get the authenticated player's Poker Party wallet and bonus cooldown")
            .Produces<PokerWalletStatus>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/claim-bonus", ClaimBonusAsync)
            .WithName("ClaimPokerPartyTimedBonus")
            .WithSummary("Claim 600 casual coins when the server-side three-hour cooldown has elapsed")
            .Produces<PokerWalletStatus>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var internalGroup = endpoints.MapGroup("/api/internal/games/poker-party/wallets")
            .WithTags("Poker Party Wallet Internal");

        internalGroup.MapGet("/{userId:guid}", GetInternalAsync)
            .WithName("GetPokerPartyWalletInternal")
            .Produces<InternalPokerWalletResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        internalGroup.MapPost("/{userId:guid}/delta", ApplyInternalDeltaAsync)
            .WithName("ApplyPokerPartyWalletDeltaInternal")
            .Produces<InternalPokerWalletResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal principal,
        PokerWalletService walletService,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Results.Unauthorized();
        }

        var wallet = await walletService.GetAsync(userId, cancellationToken);
        return wallet is null ? Results.Forbid() : Results.Ok(wallet);
    }

    private static async Task<IResult> ClaimBonusAsync(
        ClaimsPrincipal principal,
        PokerWalletService walletService,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Results.Unauthorized();
        }

        var wallet = await walletService.ClaimBonusAsync(userId, cancellationToken);
        return wallet is null ? Results.Forbid() : Results.Ok(wallet);
    }

    private static async Task<IResult> GetInternalAsync(
        Guid userId,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        PokerWalletService walletService,
        CancellationToken cancellationToken)
    {
        if (!IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value))
        {
            return Results.Unauthorized();
        }

        var coins = await walletService.GetCoinsAsync(userId, cancellationToken);
        return coins is null ? Results.NotFound() : Results.Ok(new InternalPokerWalletResponse(userId, coins.Value));
    }

    private static async Task<IResult> ApplyInternalDeltaAsync(
        Guid userId,
        [FromBody] ApplyPokerWalletDeltaRequest request,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        PokerWalletService walletService,
        CancellationToken cancellationToken)
    {
        if (!IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value))
        {
            return Results.Unauthorized();
        }

        var coins = await walletService.ApplyDeltaAsync(userId, request.Delta, request.SettlementId, cancellationToken);
        return coins is null ? Results.NotFound() : Results.Ok(new InternalPokerWalletResponse(userId, coins.Value));
    }

    internal static bool IsAuthorizedInternalRequest(
        HttpContext context,
        IConfiguration configuration,
        JwtOptions jwtOptions)
    {
        if (!context.Request.Headers.TryGetValue(InternalWalletHeader, out var providedValues))
        {
            return false;
        }

        var provided = providedValues.ToString().Trim();
        if (string.IsNullOrEmpty(provided))
        {
            return false;
        }

        var expected = ResolveInternalKey(configuration["PokerWallet:InternalKey"], jwtOptions.SigningKeyBase64);
        if (string.IsNullOrEmpty(expected))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }

    private static string? ResolveInternalKey(string? configuredKey, string? signingKeyBase64)
    {
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            return configuredKey.Trim();
        }

        if (string.IsNullOrWhiteSpace(signingKeyBase64))
        {
            return null;
        }

        try
        {
            var signingBytes = Convert.FromBase64String(signingKeyBase64);
            var tag = HMACSHA256.HashData(signingBytes, "internal-poker-wallet-v1"u8);
            return Convert.ToHexString(tag);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId)
        && userId != Guid.Empty;

    /// <param name="Delta">Signed coin change.</param>
    /// <param name="SettlementId">Id chosen by the game server; retries with the same id are applied once.</param>
    public sealed record ApplyPokerWalletDeltaRequest(long Delta, Guid? SettlementId = null);

    public sealed record InternalPokerWalletResponse(Guid UserId, long Coins);
}
