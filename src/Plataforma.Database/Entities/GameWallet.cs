namespace Plataforma.Database.Entities;

/// <summary>
/// Stores a player's spendable and timed-reward balance for one owned game.
/// </summary>
public sealed class GameWallet
{
    /// <summary>Gets or sets the owning player identifier.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the game identifier.</summary>
    public Guid GameId { get; set; }

    /// <summary>Gets or sets the spendable casual coin balance.</summary>
    public long Coins { get; set; }

    /// <summary>Gets or sets the last successful timed reward claim in UTC.</summary>
    public DateTime? LastBonusClaimedAtUtc { get; set; }

    /// <summary>Gets or sets when the wallet was created in UTC.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Gets or sets when the wallet was last updated in UTC.</summary>
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>
/// Receipt of a coin change reported by a game server. Its id is chosen by the server, so a retried report
/// (after a timeout) is recognized and never applied twice.
/// </summary>
public sealed class GameWalletDeltaReceipt
{
    /// <summary>Gets or sets the settlement identifier given by the game server.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the player.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the game.</summary>
    public Guid GameId { get; set; }

    /// <summary>Gets or sets the signed coin change.</summary>
    public long Delta { get; set; }

    /// <summary>Gets or sets when it was applied, in UTC.</summary>
    public DateTime AppliedAtUtc { get; set; }
}
