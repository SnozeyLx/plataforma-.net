using Games.MassiveServer.Contracts;

namespace Games.MassiveServer.Services;

public interface ICoopLobbyService
{
    CoopLobbyOperationResult Create(
        Guid userId,
        string? playerName,
        string? lobbyName,
        bool isPrivate = false,
        string? password = null,
        string? gameMode = "poker",
        bool allowBots = false,
        bool chipTable = false,
        long roundStake = 0,
        string? scenery = null);

    IReadOnlyList<CoopLobbySummaryResponse> List();

    CoopLobbyResponse? Get(Guid lobbyId, Guid userId);

    CoopLobbyOperationResult Join(
        Guid lobbyId,
        Guid userId,
        string? playerName,
        CoopLobbyRole role,
        string? password = null);

    bool Leave(Guid lobbyId, Guid userId);

    bool Heartbeat(Guid lobbyId, Guid userId);

    /// <summary>Closes the room right away (used when nobody has been connected to its table for a while).</summary>
    bool Close(Guid lobbyId);

    /// <summary>Per-round stake (ÚLTIMA!, 0 otherwise) and set dressing chosen when the room was created.</summary>
    (long RoundStake, string Scenery) GetTableSettings(Guid lobbyId);

    /// <summary>Publishes a stake the table agreed on (unanimous vote) so the room list shows it.</summary>
    void UpdateRoundStake(Guid lobbyId, long roundStake);

    /// <summary>Whether the room is a chip table (created by staff, chips from the inventory, no bots).</summary>
    bool IsChipTable(Guid lobbyId);

    /// <summary>Publishes the live table state (seated players, bots rule) reported by the game server.</summary>
    void UpdateTableState(Guid lobbyId, int seatedCount, int seatedHumanCount, bool allowBots);
}
