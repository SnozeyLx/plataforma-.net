using Plataforma.ApiDocs;
using Games.MassiveServer.Configuration;
using Games.MassiveServer.Contracts;
using Games.MassiveServer.Services;
using Microsoft.Extensions.Options;

namespace Games.MassiveServer.Endpoints;

public static class CoopLobbyEndpoints
{
    public static RouteGroupBuilder MapCoopLobbyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/coop/lobbies")
            .WithTags("Coop Lobbies")
            .RequiresPlatformTokenInDocs();

        group.MapGet("/modes", ListModesAsync)
            .WithName("ListCoopGameModes")
            .WithSummary("List supported card game modes and table capacities")
            .RequireRateLimiting("matchmaking-read")
            .Produces<CoopGameModeListResponse>();

        group.MapGet("/", ListAsync)
            .WithName("ListCoopLobbies")
            .WithSummary("List open cooperative game rooms")
            .RequireRateLimiting("matchmaking-read")
            .Produces<CoopLobbyListResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost("/", CreateAsync)
            .WithName("CreateCoopLobby")
            .WithSummary("Create a cooperative game room")
            .RequireRateLimiting("matchmaking-write")
            .Produces<CoopLobbyResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status409Conflict);

        group.MapGet("/{lobbyId:guid}", GetAsync)
            .WithName("GetCoopLobby")
            .WithSummary("Get room details and player/spectator counts")
            .RequireRateLimiting("matchmaking-read")
            .Produces<CoopLobbyResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/{lobbyId:guid}", CloseChipTableAsync)
            .WithName("CloseCoopChipTable")
            .WithSummary("Close an empty chip table (platform staff and studios)")
            .RequireRateLimiting("matchmaking-write")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/{lobbyId:guid}/members", JoinAsync)
            .WithName("JoinCoopLobby")
            .WithSummary("Join a room as a player or spectator")
            .RequireRateLimiting("matchmaking-write")
            .Produces<CoopLobbyResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/{lobbyId:guid}/connect", ConnectToLobbyAsync)
            .WithName("ConnectToCoopLobby")
            .WithSummary("Request a connection ticket for the room's shared game session")
            .RequireRateLimiting("matchmaking-write")
            .Produces<MatchmakingTicketResponse>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/{lobbyId:guid}/heartbeat", HeartbeatAsync)
            .WithName("HeartbeatCoopLobby")
            .WithSummary("Keep the authenticated room membership active")
            .RequireRateLimiting("matchmaking-write")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/{lobbyId:guid}/members/me", LeaveAsync)
            .WithName("LeaveCoopLobby")
            .WithSummary("Leave the current room")
            .RequireRateLimiting("matchmaking-write")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        return auth is null
            ? TypedResults.Unauthorized()
            : TypedResults.Ok(new CoopLobbyListResponse(lobbyService.List()));
    }

    private static IResult ListModesAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        var modes = CardGameModeCatalog.All
            .Select(spec => new CoopGameModeOptionResponse(
                spec.Code,
                spec.DisplayName,
                spec.GameKind,
                spec.MaxSeats,
                spec.MinPlayersToStart,
                spec.AllowsSoloWithHouse))
            .ToArray();
        return TypedResults.Ok(new CoopGameModeListResponse(modes));
    }

    private static async Task<IResult> CreateAsync(
        CreateCoopLobbyRequest? request,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        IOptions<GameAuthOptions> gameAuthOptions,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        if (!await HasRequiredEntitlementAsync(auth, tokenValidator, gameAuthOptions, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        var chipTable = request?.ChipTable ?? false;
        if (chipTable && !await tokenValidator.CanHostChipTablesAsync(auth.AccessToken, cancellationToken))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Only the platform staff and studios can open chip tables.");
        }

        var result = lobbyService.Create(
            auth.Player.UserId,
            auth.Player.PlayerName,
            request?.Name,
            request?.IsPrivate ?? false,
            request?.Password,
            request?.GameMode ?? "poker",
            request?.AllowBots ?? false,
            chipTable,
            request?.RoundStake ?? 0,
            request?.Scenery);
        return result.Status switch
        {
            CoopLobbyOperationStatus.Success => TypedResults.Created(
                $"/api/coop/lobbies/{result.Lobby!.LobbyId}",
                result.Lobby),
            CoopLobbyOperationStatus.InvalidName => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Room name must contain 3 to 32 characters."),
            CoopLobbyOperationStatus.InvalidPassword => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Private rooms require a password between 4 and 64 characters; public rooms cannot set one."),
            CoopLobbyOperationStatus.UnsupportedGameMode => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The requested game mode is not available."),
            CoopLobbyOperationStatus.AlreadyInLobby => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Leave your current room before creating another one."),
            _ => Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The room service has reached its current capacity.")
        };
    }

    private static async Task<IResult> GetAsync(
        Guid lobbyId,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        var lobby = lobbyService.Get(lobbyId, auth.Player.UserId);
        return lobby is null ? TypedResults.NotFound() : TypedResults.Ok(lobby);
    }

    private static async Task<IResult> JoinAsync(
        Guid lobbyId,
        JoinCoopLobbyRequest? request,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        IOptions<GameAuthOptions> gameAuthOptions,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        if (!await HasRequiredEntitlementAsync(auth, tokenValidator, gameAuthOptions, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (!TryParseRole(request?.Role, out var role))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Role must be 'player' or 'spectator'.");
        }

        var result = lobbyService.Join(
            lobbyId,
            auth.Player.UserId,
            auth.Player.PlayerName,
            role,
            request?.Password);
        return result.Status switch
        {
            CoopLobbyOperationStatus.Success => TypedResults.Ok(result.Lobby!),
            CoopLobbyOperationStatus.NotFound => TypedResults.NotFound(),
            CoopLobbyOperationStatus.AlreadyInLobby => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Leave your current room before joining another one."),
            CoopLobbyOperationStatus.RoleCapacityReached => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: role == CoopLobbyRole.Player
                    ? "This room has no player seats available."
                    : "This room has no spectator spaces available."),
            CoopLobbyOperationStatus.InvalidPassword => Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "The room password is incorrect."),
            _ => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The room request is invalid.")
        };
    }

    private static async Task<IResult> ConnectToLobbyAsync(
        Guid lobbyId,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        IMatchmakingService matchmakingService,
        IOptions<GameAuthOptions> gameAuthOptions,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        if (!await HasRequiredEntitlementAsync(auth, tokenValidator, gameAuthOptions, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        var lobby = lobbyService.Get(lobbyId, auth.Player.UserId);
        if (lobby is null)
        {
            return TypedResults.NotFound();
        }

        if (lobby.MyRole is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Join the room before requesting a game connection.");
        }

        var isSpectator = string.Equals(lobby.MyRole, "spectator", StringComparison.Ordinal);
        long startingCoins = TableGameSupport.DefaultStarterCoins;
        if (!isSpectator && !lobby.AllowBots && !lobby.IsChipTable && CardGameModeCatalog.IsSupported(lobby.GameMode))
        {
            startingCoins = await tokenValidator.GetPokerWalletBalanceAsync(
                auth.Player.UserId,
                auth.AccessToken,
                cancellationToken) ?? TableGameSupport.DefaultStarterCoins;
        }

        var ticket = matchmakingService.EnqueueForLobby(
            auth.Player.UserId,
            auth.Player.PlayerName,
            lobbyId,
            lobby.GameMode,
            isSpectator,
            lobby.AllowBots,
            startingCoins);
        return ticket is null
            ? Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This account already has an active ticket for another room or match.")
            : TypedResults.Accepted($"/api/matchmaking/tickets/{ticket.TicketId}", ticket);
    }

    private static async Task<IResult> HeartbeatAsync(
        Guid lobbyId,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        return lobbyService.Heartbeat(lobbyId, auth.Player.UserId)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<IResult> LeaveAsync(
        Guid lobbyId,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(
            context,
            tokenValidator,
            cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        return lobbyService.Leave(lobbyId, auth.Player.UserId)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<bool> HasRequiredEntitlementAsync(
        AuthenticatedGamePlayer auth,
        IPlatformTokenValidator tokenValidator,
        IOptions<GameAuthOptions> gameAuthOptions,
        CancellationToken cancellationToken)
    {
        var requiredGameSlug = gameAuthOptions.Value.RequiredGameSlug;
        return string.IsNullOrWhiteSpace(requiredGameSlug)
            || await tokenValidator.HasEntitlementAsync(
                auth.AccessToken,
                requiredGameSlug.Trim(),
                cancellationToken);
    }

    private static bool TryParseRole(string? value, out CoopLobbyRole role)
    {
        if (string.Equals(value, "player", StringComparison.OrdinalIgnoreCase))
        {
            role = CoopLobbyRole.Player;
            return true;
        }

        if (string.Equals(value, "spectator", StringComparison.OrdinalIgnoreCase))
        {
            role = CoopLobbyRole.Spectator;
            return true;
        }

        role = default;
        return false;
    }

    private static async Task<IResult> CloseChipTableAsync(
        Guid lobbyId,
        HttpContext context,
        IPlatformTokenValidator tokenValidator,
        ICoopLobbyService lobbyService,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var auth = await GameEndpointAuthorization.AuthenticateAsync(context, tokenValidator, cancellationToken);
        if (auth is null)
        {
            return TypedResults.Unauthorized();
        }

        var lobby = lobbyService.Get(lobbyId, auth.Player.UserId);
        if (lobby is null || !lobby.IsChipTable)
        {
            return TypedResults.NotFound();
        }

        if (!await tokenValidator.CanHostChipTablesAsync(auth.AccessToken, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (lobby.SeatedCount > 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Players are still seated: wait until everyone leaves the table.");
        }

        lobbyService.Close(lobbyId);
        return TypedResults.NoContent();
    }

    public sealed record CreateCoopLobbyRequest(
        string? Name,
        bool IsPrivate = false,
        string? Password = null,
        string? GameMode = "poker",
        bool AllowBots = false,
        bool ChipTable = false,
        long RoundStake = 0,
        string? Scenery = null);

    public sealed record JoinCoopLobbyRequest(string? Role, string? Password = null);
}
