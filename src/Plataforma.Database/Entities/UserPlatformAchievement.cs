namespace Plataforma.Database.Entities;

/// <summary>
/// Tracks a player's progress toward a platform-wide achievement.
/// </summary>
public sealed class UserPlatformAchievement
{
    public Guid UserId { get; set; }

    public Guid PlatformAchievementId { get; set; }

    public long ProgressCurrent { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
