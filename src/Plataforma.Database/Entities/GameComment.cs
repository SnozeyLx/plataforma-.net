namespace Plataforma.Database.Entities;

/// <summary>
/// A short public message on a game's store page discussion.
/// </summary>
public sealed class GameComment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GameId { get; set; }

    public Guid UserId { get; set; }

    public string Body { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
}
