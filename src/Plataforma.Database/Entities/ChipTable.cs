namespace Plataforma.Database.Entities;

/// <summary>
/// State of a player's seat at a chip table.
/// </summary>
public enum ChipTableSessionStatus
{
    /// <summary>The player is at the table with chips in play.</summary>
    Open = 0,

    /// <summary>The player left (or was swept) and got the final stack back as chips.</summary>
    Closed = 1
}

/// <summary>
/// One player's stay at a chip table: the chips brought in (marked <see cref="InventoryItemStatus.InPlay"/>),
/// the current stack after each settled hand and, on leaving, the chips paid back.
/// </summary>
public sealed class ChipTableSession
{
    /// <summary>Gets or sets the session identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the player.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the game the chips belong to.</summary>
    public Guid GameId { get; set; }

    /// <summary>Gets or sets the table identifier given by the game server (e.g. the lobby id).</summary>
    public string TableKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the face value brought to the table, in chip units.</summary>
    public long BuyInUnits { get; set; }

    /// <summary>Gets or sets the current stack, in chip units, as of the last settled hand.</summary>
    public long StackUnits { get; set; }

    /// <summary>Gets or sets the state.</summary>
    public ChipTableSessionStatus Status { get; set; } = ChipTableSessionStatus.Open;

    /// <summary>Gets or sets why the session closed (e.g. <c>Left</c>, <c>Swept</c>).</summary>
    public string? CloseReason { get; set; }

    /// <summary>Gets or sets when the player sat down, in UTC.</summary>
    public DateTime OpenedAtUtc { get; set; }

    /// <summary>Gets or sets when the game server last reported this session (hand or heartbeat), in UTC.</summary>
    public DateTime LastSeenAtUtc { get; set; }

    /// <summary>Gets or sets when the session closed, in UTC.</summary>
    public DateTime? ClosedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the player while the session is open, and <c>null</c> once closed. Its unique index lets the
    /// database itself refuse a second open table for the same player, even when two buy-ins race.
    /// </summary>
    public Guid? OpenUserId { get; set; }

    /// <summary>
    /// Gets or sets the game server's identifier of the buy-in request. Unique: a retried buy-in (after a timeout)
    /// returns the session it already created instead of locking the chips twice.
    /// </summary>
    public Guid? RequestId { get; set; }
}

/// <summary>
/// Marks a hand of a chip table as settled, so a retried report never applies twice.
/// </summary>
public sealed class ChipHandSettlement
{
    /// <summary>Gets or sets the record identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the table.</summary>
    public string TableKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the hand identifier given by the game server.</summary>
    public string HandKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the total chip units moved between players in the hand.</summary>
    public long MovedUnits { get; set; }

    /// <summary>Gets or sets when the hand was settled, in UTC.</summary>
    public DateTime SettledAtUtc { get; set; }
}
