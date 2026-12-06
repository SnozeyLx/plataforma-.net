using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Contracts;

/// <summary>How many chips of one denomination a player holds.</summary>
public sealed record ChipDenominationResponse(string ItemSlug, string Name, int FaceValue, int FreeCount, int InPlayCount, string? ImageUrl);

/// <summary>A player's chips for one game: free to bring to a table, and in play right now.</summary>
public sealed record ChipWalletResponse(
    string GameSlug,
    long FreeUnits,
    long InPlayUnits,
    IReadOnlyList<ChipDenominationResponse> Denominations,
    ChipSessionResponse? OpenSession);

/// <summary>A player's stay at a chip table.</summary>
public sealed record ChipSessionResponse(
    Guid SessionId,
    Guid UserId,
    string TableKey,
    long BuyInUnits,
    long StackUnits,
    ChipTableSessionStatus Status,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc);

/// <summary>Chips of one denomination brought to (or paid back from) a table.</summary>
public sealed record ChipCountRequest(int FaceValue, int Count);

/// <summary>Request from the game server to seat a player with chips from the inventory.</summary>
public sealed record ChipBuyInRequest(Guid UserId, string GameSlug, IReadOnlyList<ChipCountRequest> Chips, Guid? RequestId = null);

/// <summary>One player's stack after a hand.</summary>
public sealed record ChipStackReport(Guid SessionId, long StackUnits);

/// <summary>Request from the game server to settle a finished hand.</summary>
public sealed record ChipHandSettlementRequest(string HandKey, IReadOnlyList<ChipStackReport> Stacks);

/// <summary>Result of settling a hand.</summary>
public sealed record ChipHandSettlementResponse(string TableKey, string HandKey, long MovedUnits, bool AlreadySettled);

/// <summary>Request from the game server to keep sessions alive while players sit without hands being played.</summary>
public sealed record ChipHeartbeatRequest(IReadOnlyList<Guid> SessionIds);

/// <summary>Request from the game server to pay a player back as chips when they leave the table.</summary>
public sealed record ChipCashOutRequest(string? Reason);

/// <summary>Result of leaving a chip table.</summary>
public sealed record ChipCashOutResponse(
    Guid SessionId,
    Guid UserId,
    long BuyInUnits,
    long FinalUnits,
    long NetUnits,
    IReadOnlyList<ChipCountRequest> ChipsReturned);
