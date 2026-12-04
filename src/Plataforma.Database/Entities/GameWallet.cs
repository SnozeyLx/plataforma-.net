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
