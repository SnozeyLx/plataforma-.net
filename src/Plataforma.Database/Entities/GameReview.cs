namespace Plataforma.Database.Entities;

/// <summary>
/// A player's recommendation of a game they own (one per player and game), shown on the store page.
/// </summary>
public sealed class GameReview
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GameId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Gets or sets whether the player recommends the game (thumbs up) or not.</summary>
    public bool IsRecommended { get; set; }

    public string Body { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
