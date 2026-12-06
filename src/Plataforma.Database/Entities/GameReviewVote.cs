namespace Plataforma.Database.Entities;

/// <summary>
/// A player's reaction to someone else's review ("Útil? Sim/Não" and "Engraçada"). One row per player and review.
/// </summary>
public sealed class GameReviewVote
{
    public Guid ReviewId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Gets or sets <c>true</c> (helpful), <c>false</c> (not helpful) or <c>null</c> (no helpfulness vote).</summary>
    public bool? IsHelpful { get; set; }

    /// <summary>Gets or sets whether the player marked the review as funny.</summary>
    public bool IsFunny { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
