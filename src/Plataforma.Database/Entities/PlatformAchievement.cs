namespace Plataforma.Database.Entities;

/// <summary>
/// Defines a platform-wide milestone achievement earned across ON FIRE (distinct from per-game achievements).
/// </summary>
public sealed class PlatformAchievement
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string BadgeIconKey { get; set; } = "ember";

    public int Points { get; set; }

    public long TargetProgress { get; set; } = 1;

    public AchievementStatus Status { get; set; } = AchievementStatus.Active;

    public DateTime CreatedAtUtc { get; set; }
}
