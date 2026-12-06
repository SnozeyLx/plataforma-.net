using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Endpoints;

/// <summary>
/// Maps public store catalog, studio pages, wishlist, library favorites, platform achievements, and notifications.
/// </summary>
public static class StoreAndSocialFeatureEndpoints
{
    public static IEndpointRouteBuilder MapStoreAndSocialFeatureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var storeGroup = endpoints.MapGroup("/api/store")
            .WithTags("Store")
            .RequireRateLimiting("standard");

        storeGroup.MapGet("/games", GetGamesAsync)
            .WithName("GetStoreGames")
            .WithSummary("Search and filter published games in the store catalog")
            .AllowAnonymous();

        storeGroup.MapGet("/games/{slug}", GetGameDetailAsync)
            .WithName("GetStoreGameDetail")
            .WithSummary("Get full store game page data, WebGL lock/unlock status, studio link, and requirements")
            .AllowAnonymous();

        storeGroup.MapGet("/top-sellers", GetTopSellersAsync)
            .WithName("GetStoreTopSellers")
            .WithSummary("Best-selling published games by paid purchases in the last days (default 30)")
            .AllowAnonymous();

        storeGroup.MapGet("/games/{slug}/reviews", GetReviewsAsync)
            .WithName("GetGameReviews")
            .WithSummary("Review summaries (overall, last 30 days, per platform), the viewer's review and a page of reviews (filter: all|positive|negative; sort: helpful|recent; platform: all|webgl|windows)")
            .AllowAnonymous()
            .Produces<GameReviewPageResponse>()
            .Produces(StatusCodes.Status404NotFound);

        storeGroup.MapPut("/games/{slug}/reviews", UpsertReviewAsync)
            .WithName("UpsertGameReview")
            .WithSummary("Create or edit the viewer's review; only players who own the game can review it")
            .RequireAuthorization()
            .Accepts<UpsertGameReviewRequest>("application/json")
            .Produces<GameReviewResponse>()
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status400BadRequest);

        storeGroup.MapPut("/games/{slug}/reviews/{reviewId:guid}/vote", VoteReviewAsync)
            .WithName("VoteGameReview")
            .WithSummary("React to another player's review: helpful yes/no (or null to clear) and funny")
            .RequireAuthorization()
            .Accepts<VoteGameReviewRequest>("application/json")
            .Produces<GameReviewResponse>()
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        storeGroup.MapDelete("/games/{slug}/reviews", DeleteReviewAsync)
            .WithName("DeleteGameReview")
            .WithSummary("Delete the viewer's review")
            .RequireAuthorization();

        storeGroup.MapGet("/games/{slug}/comments", GetCommentsAsync)
            .WithName("GetGameComments")
            .WithSummary("Newest-first page of the game's public comments")
            .AllowAnonymous()
            .Produces<GameCommentPageResponse>()
            .Produces(StatusCodes.Status404NotFound);

        storeGroup.MapPost("/games/{slug}/comments", CreateCommentAsync)
            .WithName("CreateGameComment")
            .WithSummary("Post a comment on the game page (cooldown and daily limit per player)")
            .RequireAuthorization()
            .RequireRateLimiting("strict")
            .Accepts<CreateGameCommentRequest>("application/json")
            .Produces<GameCommentResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status409Conflict);

        storeGroup.MapDelete("/games/{slug}/comments/{commentId:guid}", DeleteCommentAsync)
            .WithName("DeleteGameComment")
            .WithSummary("Delete a comment (its author or an admin)")
            .RequireAuthorization();

        storeGroup.MapPost("/games/{slug}/acquire", AcquireFreeGameAsync)
            .WithName("AcquireFreeStoreGame")
            .WithSummary("Acquire a R$ 0,00 published game immediately without requiring wallet balance or payment gateway")
            .RequireAuthorization()
            .Produces<StoreCheckoutResultResponse>()
            .Produces(StatusCodes.Status402PaymentRequired)
            .Produces(StatusCodes.Status404NotFound);

        storeGroup.MapPost("/checkout", CheckoutAsync)
            .WithName("CheckoutStoreGames")
            .WithSummary("Complete checkout for R$ 0,00 orders without requiring payment balance, granting entitlements cleanly")
            .RequireAuthorization()
            .Accepts<StoreCheckoutRequest>("application/json")
            .Produces<StoreCheckoutResultResponse>()
            .Produces(StatusCodes.Status402PaymentRequired)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();

        storeGroup.MapPut("/games/{slug}/featured", SetGameFeaturedAsync)
            .WithName("SetStoreGameFeatured")
            .WithSummary("Marks or unmarks a published game as featured in the Home hero carousel (admin only)")
            .RequireAuthorization()
            .Accepts<SetGameFeaturedRequest>("application/json")
            .Produces<SetGameFeaturedResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        var studiosGroup = endpoints.MapGroup("/api/studios")
            .WithTags("Studios")
            .RequireRateLimiting("standard");

        studiosGroup.MapGet("/{slug}", GetStudioAsync)
            .WithName("GetStudioDetail")
            .WithSummary("Get a producer/studio page with its published games and follower count")
            .AllowAnonymous();

        studiosGroup.MapPost("/{slug}/follow", FollowStudioAsync)
            .WithName("FollowStudio")
            .WithSummary("Follow a producer/studio")
            .RequireAuthorization();

        studiosGroup.MapDelete("/{slug}/follow", UnfollowStudioAsync)
            .WithName("UnfollowStudio")
            .WithSummary("Unfollow a producer/studio")
            .RequireAuthorization();

        var wishlistGroup = endpoints.MapGroup("/api/wishlist")
            .WithTags("Wishlist")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        wishlistGroup.MapGet("", GetWishlistAsync)
            .WithName("GetWishlist")
            .WithSummary("List games on the current player's wishlist");

        wishlistGroup.MapPost("/{slug}", AddWishlistAsync)
            .WithName("AddWishlistItem")
            .WithSummary("Add a game to the current player's wishlist");

        wishlistGroup.MapPut("/{slug}", UpdateWishlistAsync)
            .WithName("UpdateWishlistItem")
            .WithSummary("Update wishlist discount alert preference for a game")
            .Accepts<WishlistUpdateRequest>("application/json");

        wishlistGroup.MapDelete("/{slug}", RemoveWishlistAsync)
            .WithName("RemoveWishlistItem")
            .WithSummary("Remove a game from the current player's wishlist");

        endpoints.MapGet("/api/platform-achievements", GetPlatformAchievementsAsync)
            .WithTags("Platform achievements")
            .WithName("GetPlatformAchievements")
            .WithSummary("Get platform-wide milestone achievements and player progress")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        endpoints.MapGet("/api/game-achievements", GetGameAchievementsAsync)
            .WithTags("Game achievements")
            .WithName("GetGameAchievements")
            .WithSummary("Get achievements of every owned game with player progress and global unlock rates")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        var notificationsGroup = endpoints.MapGroup("/api/notifications")
            .WithTags("Notifications")
            .RequireAuthorization()
            .RequireRateLimiting("standard");

        notificationsGroup.MapGet("", GetNotificationsAsync)
            .WithName("GetNotifications")
            .WithSummary("Get persisted notifications and unread count");

        notificationsGroup.MapPost("/{notificationId:guid}/read", MarkNotificationReadAsync)
            .WithName("MarkNotificationRead")
            .WithSummary("Mark a notification as read");

        notificationsGroup.MapPost("/read-all", MarkAllNotificationsReadAsync)
            .WithName("MarkAllNotificationsRead")
            .WithSummary("Mark all notifications for the current player as read");

        return endpoints;
    }

    private sealed record MarkNotificationsReadResponse(int MarkedCount);

    private static async Task<Ok<IReadOnlyList<StoreGameCardResponse>>> GetGamesAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        string? q = null,
        string? category = null,
        string? platform = null,
        bool featuredOnly = false,
        CancellationToken cancellationToken = default)
    {
        var games = await storeService.GetGamesAsync(
            TryGetUserId(principal),
            q,
            category,
            platform,
            featuredOnly,
            cancellationToken);
        return TypedResults.Ok(games);
    }

    private static async Task<Results<Ok<StoreGameDetailResponse>, NotFound>> GetGameDetailAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var detail = await storeService.GetGameDetailAsync(TryGetUserId(principal), slug, cancellationToken);
        return detail is null ? TypedResults.NotFound() : TypedResults.Ok(detail);
    }

    private static async Task<Ok<IReadOnlyList<StoreGameCardResponse>>> GetTopSellersAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        int days = 30,
        int limit = 8,
        CancellationToken cancellationToken = default) =>
        TypedResults.Ok(await storeService.GetTopSellersAsync(TryGetUserId(principal), days, limit, cancellationToken));

    private static async Task<IResult> GetReviewsAsync(
        string slug,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        string? filter = null,
        string? cursor = null,
        int limit = 10,
        string? sort = null,
        string? platform = null,
        CancellationToken cancellationToken = default) =>
        WalletEndpointHelpers.ToHttpResult(
            await community.GetReviewsAsync(TryGetUserId(principal), slug, filter, cursor, limit, cancellationToken, sort, platform));

    private static async Task<IResult> VoteReviewAsync(
        string slug,
        Guid reviewId,
        VoteGameReviewRequest? request,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return WalletEndpointHelpers.ToHttpResult(await community.VoteReviewAsync(
            userId.Value, slug, reviewId, request ?? new VoteGameReviewRequest(null, false), cancellationToken));
    }

    private static async Task<IResult> UpsertReviewAsync(
        string slug,
        UpsertGameReviewRequest? request,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        if (request is null)
        {
            return TypedResults.Problem(detail: "Envie a recomendação e o texto da avaliação.", statusCode: StatusCodes.Status400BadRequest);
        }

        return WalletEndpointHelpers.ToHttpResult(
            await community.UpsertReviewAsync(userId.Value, slug, request, cancellationToken));
    }

    private static async Task<IResult> DeleteReviewAsync(
        string slug,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        var result = await community.DeleteReviewAsync(userId.Value, slug, cancellationToken);
        return result.Status == ServiceResultStatus.Ok ? TypedResults.NoContent() : WalletEndpointHelpers.ToHttpResult(result);
    }

    private static async Task<IResult> GetCommentsAsync(
        string slug,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        string? cursor = null,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = TryGetUserId(principal);
        var isAdmin = userId.HasValue
            && await AdminAuthorizationHelper.IsAdminAsync(principal, userId.Value, adminOptions.Value, userManager);
        return WalletEndpointHelpers.ToHttpResult(
            await community.GetCommentsAsync(userId, isAdmin, slug, cursor, limit, cancellationToken));
    }

    private static async Task<IResult> CreateCommentAsync(
        string slug,
        CreateGameCommentRequest? request,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return WalletEndpointHelpers.ToHttpResult(
            await community.CreateCommentAsync(userId.Value, slug, request ?? new CreateGameCommentRequest(null), cancellationToken));
    }

    private static async Task<IResult> DeleteCommentAsync(
        string slug,
        Guid commentId,
        ClaimsPrincipal principal,
        IGameCommunityService community,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        var isAdmin = await AdminAuthorizationHelper.IsAdminAsync(principal, userId.Value, adminOptions.Value, userManager);
        var result = await community.DeleteCommentAsync(userId.Value, isAdmin, slug, commentId, cancellationToken);
        return result.Status == ServiceResultStatus.Ok ? TypedResults.NoContent() : WalletEndpointHelpers.ToHttpResult(result);
    }

    private static async Task<Results<Ok<StudioDetailResponse>, NotFound>> GetStudioAsync(
        string slug,
        string? q,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var studio = await storeService.GetStudioDetailAsync(TryGetUserId(principal), slug, q, cancellationToken);
        return studio is null ? TypedResults.NotFound() : TypedResults.Ok(studio);
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> FollowStudioAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return await storeService.FollowStudioAsync(userId.Value, slug, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> UnfollowStudioAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return await storeService.UnfollowStudioAsync(userId.Value, slug, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<IReadOnlyList<WishlistItemResponse>>, UnauthorizedHttpResult>> GetWishlistAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await storeService.GetWishlistAsync(userId.Value, cancellationToken));
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> AddWishlistAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return await storeService.UpsertWishlistAsync(userId.Value, slug, notifyOnDiscount: true, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> UpdateWishlistAsync(
        string slug,
        WishlistUpdateRequest? request,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        var notify = request?.NotifyOnDiscount ?? true;
        return await storeService.UpsertWishlistAsync(userId.Value, slug, notify, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> RemoveWishlistAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return await storeService.RemoveFromWishlistAsync(userId.Value, slug, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<IReadOnlyList<PlatformAchievementResponse>>, UnauthorizedHttpResult>> GetPlatformAchievementsAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await storeService.GetPlatformAchievementsAsync(userId.Value, cancellationToken));
    }

    private static async Task<Results<Ok<IReadOnlyList<GameAchievementGroupResponse>>, UnauthorizedHttpResult>> GetGameAchievementsAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await storeService.GetGameAchievementsAsync(userId.Value, cancellationToken));
    }

    private static async Task<Results<Ok<NotificationFeedResponse>, UnauthorizedHttpResult>> GetNotificationsAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await storeService.GetNotificationsAsync(userId.Value, limit == 0 ? 20 : limit, cancellationToken));
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, NotFound>> MarkNotificationReadAsync(
        Guid notificationId,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        return await storeService.MarkNotificationReadAsync(userId.Value, notificationId, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<MarkNotificationsReadResponse>, UnauthorizedHttpResult>> MarkAllNotificationsReadAsync(
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        var count = await storeService.MarkAllNotificationsReadAsync(userId.Value, cancellationToken);
        return TypedResults.Ok(new MarkNotificationsReadResponse(count));
    }

    private static async Task<IResult> AcquireFreeGameAsync(
        string slug,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await storeService.CheckoutGamesAsync(userId.Value, [slug], "free", cancellationToken);
        return MapCheckoutOutcome(outcome);
    }

    private static async Task<IResult> CheckoutAsync(
        StoreCheckoutRequest? request,
        ClaimsPrincipal principal,
        IStoreCatalogService storeService,
        IWalletService walletService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        if (request?.GameSlugs is null || request.GameSlugs.Count == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["gameSlugs"] = ["Informe ao menos um jogo para concluir o pedido."]
            });
        }

        var outcome = await storeService.CheckoutGamesAsync(
            userId.Value,
            request.GameSlugs,
            request.PaymentMethod,
            cancellationToken);

        // Free orders complete above; paid orders are debited from the wallet balance.
        if (outcome.Status == StoreCheckoutStatus.PaymentRequired
            && string.Equals(request.PaymentMethod, "wallet", StringComparison.OrdinalIgnoreCase))
        {
            return WalletEndpointHelpers.ToHttpResult(
                await walletService.PurchaseGamesAsync(userId.Value, request.GameSlugs, cancellationToken));
        }

        return MapCheckoutOutcome(outcome);
    }

    private static IResult MapCheckoutOutcome(StoreCheckoutOutcome outcome) =>
        outcome.Status switch
        {
            StoreCheckoutStatus.Succeeded when outcome.Result is not null =>
                TypedResults.Ok(outcome.Result),
            StoreCheckoutStatus.EmptySelection =>
                TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["gameSlugs"] = [outcome.ErrorMessage ?? "Selecione ao menos um jogo."]
                }),
            StoreCheckoutStatus.GameNotFound =>
                TypedResults.Problem(
                    detail: outcome.ErrorMessage ?? "Jogo não encontrado no catálogo.",
                    statusCode: StatusCodes.Status404NotFound),
            StoreCheckoutStatus.PaymentRequired =>
                TypedResults.Problem(
                    detail: outcome.ErrorMessage ?? "Pagamento necessário para concluir a compra.",
                    statusCode: StatusCodes.Status402PaymentRequired),
            _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError)
        };

    private static async Task<IResult> SetGameFeaturedAsync(
        string slug,
        SetGameFeaturedRequest? request,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        IOptions<PlatformAdminOptions> adminOptions,
        IStoreCatalogService storeService,
        CancellationToken cancellationToken)
    {
        var userId = TryGetUserId(principal);
        if (!userId.HasValue)
        {
            return TypedResults.Unauthorized();
        }

        if (!await AdminAuthorizationHelper.IsAdminAsync(
                principal,
                userId.Value,
                adminOptions.Value,
                userManager))
        {
            return TypedResults.Forbid();
        }

        var isFeatured = request?.IsFeatured ?? false;
        var updated = await storeService.SetGameFeaturedAsync(slug, isFeatured, cancellationToken);
        return updated
            ? TypedResults.Ok(new SetGameFeaturedResponse(slug.Trim(), isFeatured))
            : TypedResults.NotFound();
    }

    private static Guid? TryGetUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId)
            ? userId
            : null;
}
