using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// Full profile details and privacy settings for the authenticated account.
/// </summary>
public sealed record PlayerProfileResponse(
    Guid UserId,
    string? PlayerName,
    int ProfileIconId,
    string? Bio = null,
    int BannerThemeId = 1,
    int PlatformLevel = 1,
    long PlatformExperience = 0,
    ProfileVisibilityScope ProfileVisibility = ProfileVisibilityScope.Public,
    ProfileVisibilityScope LibraryVisibility = ProfileVisibilityScope.FriendsOnly,
    ProfileVisibilityScope InventoryVisibility = ProfileVisibilityScope.FriendsOnly,
    FriendRequestPolicy FriendRequestPolicy = FriendRequestPolicy.Everyone,
    string PreferredLanguage = "pt-BR");

/// <summary>
/// Summary of a game owned or played by a player shown on public profiles.
/// </summary>
public sealed record PublicPlayerGameSummary(
    string Slug,
    string Title,
    string? IconUrl,
    long TotalPlaytimeSeconds,
    int Level);

/// <summary>
/// Publicly visible profile view for another player (/u/gamertag).
/// </summary>
public sealed record PublicPlayerProfileResponse(
    Guid UserId,
    string PlayerName,
    int ProfileIconId,
    int BannerThemeId,
    int PlatformLevel,
    long PlatformExperience,
    bool IsOnline,
    bool IsFriend,
    bool HasPendingRequest,
    bool IsBlocked,
    bool CanSendFriendRequest,
    bool IsPrivateProfile,
    string? Bio,
    IReadOnlyList<PublicPlayerGameSummary> Games);

/// <summary>
/// A public account returned by gamertag search.
/// </summary>
public sealed record PlayerSearchResponse(Guid UserId, string PlayerName, int ProfileIconId = 1);

/// <summary>
/// A confirmed friend in the authenticated account's friend list.
/// </summary>
public sealed record FriendResponse(
    Guid UserId,
    string PlayerName,
    DateTimeOffset FriendsSinceUtc,
    int ProfileIconId = 1,
    bool IsOnline = false,
    int UnreadCount = 0);

/// <summary>
/// State of a friend request or accepted friendship.
/// </summary>
public enum FriendRequestStatus
{
    Pending,
    Accepted
}

/// <summary>
/// A friend request sent or received by the authenticated account.
/// </summary>
public sealed record FriendRequestResponse(
    Guid RequestId,
    Guid UserId,
    string PlayerName,
    FriendRequestStatus Status,
    DateTimeOffset CreatedAtUtc,
    int ProfileIconId = 1);

/// <summary>
/// An account blocked by the authenticated account.
/// </summary>
public sealed record BlockedPlayerResponse(
    Guid UserId,
    string PlayerName,
    DateTimeOffset BlockedAtUtc);
