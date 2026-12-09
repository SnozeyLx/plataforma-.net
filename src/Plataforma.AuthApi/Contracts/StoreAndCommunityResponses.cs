using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// Compact studio metadata embedded inside game store cards and details.
/// </summary>
public sealed record StudioSummaryResponse(
    Guid StudioId,
    string Name,
    string Slug,
    string? LogoUrl,
    bool IsVerified);

/// <summary>
/// Game card returned by public store catalog searches and studio pages.
/// </summary>
public sealed record StoreGameCardResponse(
    string Slug,
    string Title,
    string? Tagline,
    string Category,
    int PriceCents,
    int DiscountPercent,
    string? IconUrl,
    string? BannerUrl,
    bool SupportsWebGl,
    bool SupportsWindows,
    bool SupportsMobile,
    bool IsFeatured,
    StudioSummaryResponse? Studio,
    bool IsOwned,
    bool IsWishlisted);

/// <summary>
/// Full game store page payload (Carousel, WebGL lock/unlock state, studio link, requirements).
/// </summary>
public sealed record StoreGameDetailResponse(
    string Slug,
    string Title,
    string? Tagline,
    string? Description,
    string Category,
    int PriceCents,
    int DiscountPercent,
    string? IconUrl,
    string? BannerUrl,
    string? TrailerUrl,
    string? ScreenshotsJson,
    string? MinRequirementsJson,
    string? RecRequirementsJson,
    string? LatestVersion,
    string? ChangelogJson,
    DateTimeOffset? ReleaseDateUtc,
    bool SupportsWebGl,
    bool SupportsWindows,
    bool SupportsMobile,
    bool IsOwned,
    bool IsWishlisted,
    bool IsFavorite,
    bool WebGlBuildAvailable,
    bool WindowsBuildAvailable,
    StudioSummaryResponse? Studio,
    string? StorePageJson = null);

/// <summary>
/// Producer / studio creator page payload with follower stats and published games.
/// </summary>
public sealed record StudioDetailResponse(
    Guid StudioId,
    string Name,
    string Slug,
    string? Description,
    string? LogoUrl,
    string? BannerUrl,
    string? WebsiteUrl,
    bool IsVerified,
    int FollowerCount,
    bool IsFollowing,
    IReadOnlyList<StoreGameCardResponse> Games);

/// <summary>
/// Game entry saved in a player's wishlist.
/// </summary>
public sealed record WishlistItemResponse(
    string Slug,
    string Title,
    string? Tagline,
    string? IconUrl,
    int PriceCents,
    int DiscountPercent,
    bool NotifyOnDiscount,
    bool SupportsWebGl,
    DateTimeOffset AddedAtUtc);

/// <summary>
/// Request payload to toggle wishlist discount alerts.
/// </summary>
public sealed record WishlistUpdateRequest(bool NotifyOnDiscount = true);

/// <summary>
/// Request payload to mark or unmark an owned game as library favorite.
/// </summary>
public sealed record FavoriteToggleRequest(bool IsFavorite);

/// <summary>
/// Platform-wide achievement item with player progress.
/// </summary>
public sealed record PlatformAchievementResponse(
    string Code,
    string Name,
    string? Description,
    string BadgeIconKey,
    int Points,
    long TargetProgress,
    long ProgressCurrent,
    DateTimeOffset? CompletedAtUtc,
    double GlobalUnlockPercent = 0);

/// <summary>
/// Per-game achievement item with player progress and global rarity.
/// </summary>
public sealed record GameAchievementResponse(
    string Code,
    string Name,
    string? Description,
    int Points,
    long TargetProgress,
    long ProgressCurrent,
    DateTimeOffset? CompletedAtUtc,
    double GlobalUnlockPercent);

/// <summary>
/// Achievements of one owned game, grouped for the achievements tab.
/// </summary>
public sealed record GameAchievementGroupResponse(
    Guid GameId,
    string Slug,
    string Name,
    string? IconUrl,
    string? BannerUrl,
    int TotalCount,
    int UnlockedCount,
    IReadOnlyList<GameAchievementResponse> Achievements);

/// <summary>
/// Notification item displayed in the topbar bell drawer.
/// </summary>
public sealed record NotificationResponse(
    Guid Id,
    NotificationType Type,
    string Title,
    string Body,
    string? ActionPath,
    bool IsRead,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Summary of notifications and unread count.
/// </summary>
public sealed record NotificationFeedResponse(
    int UnreadCount,
    IReadOnlyList<NotificationResponse> Items);

/// <summary>
/// Checkout request containing one or more store game slugs.
/// </summary>
public sealed record StoreCheckoutRequest(
    IReadOnlyList<string> GameSlugs,
    string? PaymentMethod = null);

/// <summary>
/// Result returned after store checkout or free game acquisition.
/// </summary>
public sealed record StoreCheckoutResultResponse(
    bool Succeeded,
    bool PaymentSkipped,
    int TotalCents,
    IReadOnlyList<string> AcquiredSlugs,
    string Message);

/// <summary>
/// Admin request to toggle whether a store game appears in the Home featured carousel.
/// </summary>
public sealed record SetGameFeaturedRequest(bool IsFeatured);

/// <summary>
/// Response returned after updating a game's featured status.
/// </summary>
public sealed record SetGameFeaturedResponse(string Slug, bool IsFeatured);

/// <summary>
/// One community feed post. Kind is Update (patch notes), Launch, Upcoming, Sale or Items (new market items).
/// </summary>
public sealed record CommunityPostResponse(
    string Id,
    string Kind,
    string Title,
    string Body,
    IReadOnlyList<string> Highlights,
    string GameSlug,
    string GameTitle,
    string? GameIconUrl,
    string? ImageUrl,
    string? StudioName,
    string? StudioSlug,
    string? StudioLogoUrl,
    DateTimeOffset PublishedAtUtc);
