namespace Games.MassiveServer.Contracts;

public enum CoopLobbyRole
{
    Player,
    Spectator
}

public enum CoopLobbyOperationStatus
{
    Success,
    InvalidName,
    InvalidPassword,
    UnsupportedGameMode,
    NotFound,
    AlreadyInLobby,
    RoleCapacityReached,
    ServiceCapacityReached,
    Forbidden
}

public sealed record CoopLobbyOperationResult(
    CoopLobbyOperationStatus Status,
    CoopLobbyResponse? Lobby = null);

public sealed record CoopLobbyListResponse(
    IReadOnlyList<CoopLobbySummaryResponse> Lobbies);

public sealed record CoopLobbySummaryResponse(
    Guid LobbyId,
    string Name,
    string HostName,
    int PlayerCount,
    int PlayerCapacity,
    int SpectatorCount,
    int SpectatorCapacity,
    DateTimeOffset CreatedAt,
    bool IsPrivate,
    string GameMode,
    bool AllowBots,
    int SeatedCount = 0,
    int WatchingCount = 0,
    bool IsChipTable = false,
    long RoundStake = 0,
    string Scenery = "basement-bar");

public sealed record CoopLobbyMemberResponse(
    string Name,
    string Role,
    bool IsHost);

public sealed record CoopLobbyResponse(
    Guid LobbyId,
    string Name,
    string HostName,
    int PlayerCount,
    int PlayerCapacity,
    int SpectatorCount,
    int SpectatorCapacity,
    DateTimeOffset CreatedAt,
    string? MyRole,
    IReadOnlyList<CoopLobbyMemberResponse> Members,
    bool IsPrivate,
    string GameMode,
    bool AllowBots,
    int SeatedCount = 0,
    int WatchingCount = 0,
    bool IsChipTable = false,
    long RoundStake = 0,
    string Scenery = "basement-bar");

public sealed record CoopGameModeOptionResponse(
    string Code,
    string DisplayName,
    int GameKind,
    int MaxSeats,
    int MinPlayersToStart,
    bool AllowsSoloWithHouse);

public sealed record CoopGameModeListResponse(IReadOnlyList<CoopGameModeOptionResponse> Modes);
