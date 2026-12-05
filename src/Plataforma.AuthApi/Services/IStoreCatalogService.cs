using Plataforma.AuthApi.Contracts;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Provides public store catalog, producer/studio pages, wishlist, library favorites, platform achievements, and notifications.
/// </summary>
public interface IStoreCatalogService
{
    Task<IReadOnlyList<StoreGameCardResponse>> GetGamesAsync(
        Guid? viewerUserId,
        string? query,
        string? category,
        string? platform,
        bool featuredOnly,
        CancellationToken cancellationToken);

    /// <summary>Published games with the most paid purchases in the last <paramref name="days"/> days.</summary>
    Task<IReadOnlyList<StoreGameCardResponse>> GetTopSellersAsync(
        Guid? viewerUserId,
        int days,
        int limit,
        CancellationToken cancellationToken);

    Task<StoreGameDetailResponse?> GetGameDetailAsync(
        Guid? viewerUserId,
        string slug,
        CancellationToken cancellationToken);

    Task<StudioDetailResponse?> GetStudioDetailAsync(
        Guid? viewerUserId,
        string slug,
        string? query,
        CancellationToken cancellationToken);

    Task<bool> FollowStudioAsync(Guid userId, string slug, CancellationToken cancellationToken);

    Task<bool> UnfollowStudioAsync(Guid userId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<WishlistItemResponse>> GetWishlistAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> UpsertWishlistAsync(
        Guid userId,
        string slug,
        bool notifyOnDiscount,
        CancellationToken cancellationToken);

    Task<bool> RemoveFromWishlistAsync(Guid userId, string slug, CancellationToken cancellationToken);

    Task<bool> SetFavoriteGameAsync(
        Guid userId,
        string slug,
        bool isFavorite,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformAchievementResponse>> GetPlatformAchievementsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<GameAchievementGroupResponse>> GetGameAchievementsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<NotificationFeedResponse> GetNotificationsAsync(
        Guid userId,
        int limit,
        CancellationToken cancellationToken);

    Task<bool> MarkNotificationReadAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken);

    Task<int> MarkAllNotificationsReadAsync(Guid userId, CancellationToken cancellationToken);

    Task<StoreCheckoutOutcome> CheckoutGamesAsync(
        Guid userId,
        IReadOnlyList<string> gameSlugs,
        string? paymentMethod,
        CancellationToken cancellationToken);

    Task<bool> SetGameFeaturedAsync(
        string slug,
        bool isFeatured,
        CancellationToken cancellationToken);
}

public enum StoreCheckoutStatus
{
    Succeeded,
    EmptySelection,
    GameNotFound,
    PaymentRequired
}

public sealed record StoreCheckoutOutcome(
    StoreCheckoutStatus Status,
    StoreCheckoutResultResponse? Result = null,
    string? ErrorMessage = null);
