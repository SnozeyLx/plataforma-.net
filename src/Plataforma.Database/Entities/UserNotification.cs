namespace Plataforma.Database.Entities;

/// <summary>
/// Categorizes a player notification shown in the topbar bell drawer.
/// </summary>
public enum NotificationType
{
    System = 0,
    FriendRequest = 1,
    FriendAccepted = 2,
    DirectMessage = 3,
    WishlistDiscount = 4,
    AchievementUnlocked = 5,
    Wallet = 6,
    Market = 7
}

/// <summary>
/// Persists a user-facing notification for the web portal, mobile app, and desktop launcher.
/// </summary>
public sealed class UserNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public NotificationType Type { get; set; } = NotificationType.System;

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? ActionPath { get; set; }

    public DateTime? ReadAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
