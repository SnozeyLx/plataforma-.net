using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;
using static Plataforma.AuthApi.Endpoints.WalletEndpointHelpers;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Maps the player's chip view and the internal chip table operations used by the game server
/// (buy-in, per-hand settlement, heartbeat and cash-out), protected by the internal wallet key.
/// </summary>
public static class ChipTableEndpoints
{
    /// <summary>Adds the chip endpoints to the application.</summary>
    public static IEndpointRouteBuilder MapChipTableEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/games/{gameSlug}/chips", GetChipsAsync)
            .WithTags("Chips")
            .WithName("GetPlayerChips")
            .WithSummary("Get the player's chips for a game by denomination, and the open table session if any")
            .RequireAuthorization()
            .RequireRateLimiting("standard")
            .Produces<ChipWalletResponse>();

        var internalGroup = endpoints.MapGroup("/api/internal/chip-tables")
            .WithTags("Chips Internal");
        internalGroup.MapGet("/players/{userId:guid}/{gameSlug}", GetChipsInternalAsync)
            .WithName("GetPlayerChipsInternal")
            .Produces<ChipWalletResponse>();
        internalGroup.MapPost("/{tableKey}/sessions", BuyInAsync)
            .WithName("ChipTableBuyIn")
            .Produces<ChipSessionResponse>(StatusCodes.Status201Created);
        internalGroup.MapPost("/{tableKey}/hands", SettleHandAsync)
            .WithName("ChipTableSettleHand")
            .Produces<ChipHandSettlementResponse>();
        internalGroup.MapPost("/{tableKey}/heartbeat", HeartbeatAsync)
            .WithName("ChipTableHeartbeat");
        internalGroup.MapPost("/sessions/{sessionId:guid}/cash-out", CashOutAsync)
            .WithName("ChipTableCashOut")
            .Produces<ChipCashOutResponse>();

        return endpoints;
    }

    private static async Task<IResult> GetChipsAsync(string gameSlug, ClaimsPrincipal principal, IChipTableService chips, CancellationToken cancellationToken)
    {
        if (TryGetUserId(principal) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var wallet = await chips.GetChipsAsync(userId, gameSlug, cancellationToken);
        return wallet is null ? TypedResults.NotFound() : TypedResults.Ok(wallet);
    }

    private static async Task<IResult> GetChipsInternalAsync(
        Guid userId,
        string gameSlug,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        IChipTableService chips,
        CancellationToken cancellationToken)
    {
        if (!PokerWalletEndpoints.IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value))
        {
            return Results.Unauthorized();
        }

        var wallet = await chips.GetChipsAsync(userId, gameSlug, cancellationToken);
        return wallet is null ? Results.NotFound() : Results.Ok(wallet);
    }

    private static async Task<IResult> BuyInAsync(
        string tableKey,
        [FromBody] ChipBuyInRequest request,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        IChipTableService chips,
        CancellationToken cancellationToken) =>
        !PokerWalletEndpoints.IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value)
            ? Results.Unauthorized()
            : ToHttpResult(await chips.BuyInAsync(tableKey, request, cancellationToken));

    private static async Task<IResult> SettleHandAsync(
        string tableKey,
        [FromBody] ChipHandSettlementRequest request,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        IChipTableService chips,
        CancellationToken cancellationToken) =>
        !PokerWalletEndpoints.IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value)
            ? Results.Unauthorized()
            : ToHttpResult(await chips.SettleHandAsync(tableKey, request, cancellationToken));

    private static async Task<IResult> HeartbeatAsync(
        string tableKey,
        [FromBody] ChipHeartbeatRequest request,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        IChipTableService chips,
        CancellationToken cancellationToken)
    {
        if (!PokerWalletEndpoints.IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value))
        {
            return Results.Unauthorized();
        }

        var touched = await chips.HeartbeatAsync(tableKey, request.SessionIds ?? [], cancellationToken);
        return Results.Ok(new { touched });
    }

    private static async Task<IResult> CashOutAsync(
        Guid sessionId,
        [FromBody] ChipCashOutRequest? request,
        HttpContext context,
        IConfiguration configuration,
        IOptions<JwtOptions> jwtOptions,
        IChipTableService chips,
        CancellationToken cancellationToken) =>
        !PokerWalletEndpoints.IsAuthorizedInternalRequest(context, configuration, jwtOptions.Value)
            ? Results.Unauthorized()
            : ToHttpResult(await chips.CashOutAsync(sessionId, string.IsNullOrWhiteSpace(request?.Reason) ? "Left" : request.Reason, cancellationToken));
}
