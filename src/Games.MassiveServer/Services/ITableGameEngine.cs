namespace Games.MassiveServer.Services;

/// <summary>Represents a pending persistent coin delta produced by a non-bot card table.</summary>
/// <summary>A coin change to persist for a player. <see cref="SettlementId"/> makes retries safe (applied once).</summary>
public sealed record PokerWalletSettlement(Guid UserId, long Delta)
{
    /// <summary>Gets the id sent with every attempt of this change.</summary>
    public Guid SettlementId { get; init; } = Guid.NewGuid();
}

/// <summary>Common contract implemented by all authoritative table card game engines.</summary>
public interface ITableGameEngine
{
    bool IsPersistentWallet { get; }

    /// <summary>Seat held by the member, or -1 (spectator / standing / unknown).</summary>
    int SeatIndexOf(Guid userId);

    /// <summary>Set dressing of the room (sent to clients in every snapshot).</summary>
    string Scenery { get; set; }

    void AddMember(Guid userId, string displayName, bool isSpectator, long startingCoins = TableGameSupport.PracticeCoins);

    void RemoveMember(Guid userId);

    PokerCommandResult HandleCommand(Guid userId, PokerClientCommand command);

    byte[] CreateSnapshotMessage(Guid userId);

    bool Tick(float deltaSeconds);

    IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements();

    /// <summary>False once the table switched (or was created) as a coin-backed table without bots.</summary>
    bool AllowBots { get; }

    /// <summary>Occupied seats, bots included.</summary>
    int SeatedCount { get; }

    /// <summary>Occupied seats held by human players.</summary>
    int SeatedHumanCount { get; }

    /// <summary>Every seated player voted for "no bots"; the server must load the members' persistent balances.</summary>
    bool RankedSwitchAwaitingBalances { get; }

    /// <summary>Non-spectator members whose persistent balance is needed to switch the table.</summary>
    IReadOnlyList<Guid> WalletMemberIds { get; }

    /// <summary>Delivers the loaded balances (null when loading failed, which cancels the vote).</summary>
    void ProvideRankedBalances(IReadOnlyDictionary<Guid, long>? balances);
}
