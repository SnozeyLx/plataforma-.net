namespace Plataforma.Database.Entities;

/// <summary>
/// Records a player following a game producer/studio page.
/// </summary>
public sealed class StudioFollower
{
    public Guid UserId { get; set; }

    public Guid StudioId { get; set; }

    public DateTime FollowedAtUtc { get; set; }
}
