namespace Games.MassiveServer.Services;

/// <summary>Represents a pending persistent coin delta produced by a non-bot card table.</summary>
public sealed record PokerWalletSettlement(Guid UserId, long Delta);

/// <summary>Common contract implemented by all authoritative table card game engines.</summary>
public interface ITableGameEngine
{
    bool IsPersistentWallet { get; }

    void AddMember(Guid userId, string displayName, bool isSpectator, long startingCoins = 1200);

    void RemoveMember(Guid userId);

    PokerCommandResult HandleCommand(Guid userId, PokerClientCommand command);

    byte[] CreateSnapshotMessage(Guid userId);

    bool Tick(float deltaSeconds);

    IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements();
}
