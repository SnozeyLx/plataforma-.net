using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <inheritdoc />
public sealed class StoreCatalogService(
    PlatformDbContext dbContext,
    IOptions<GameDeliveryOptions> configuredDeliveryOptions,
    TimeProvider timeProvider) : IStoreCatalogService
{
    private readonly GameDeliveryOptions _deliveryOptions = configuredDeliveryOptions.Value;

    public async Task<IReadOnlyList<StoreGameCardResponse>> GetGamesAsync(
        Guid? viewerUserId,
        string? query,
        string? category,
        string? platform,
        bool featuredOnly,
        CancellationToken cancellationToken)
    {
        var gamesQuery = dbContext.Games
            .AsNoTracking()
            .Where(game => game.Status == GameStatus.Published);

        if (featuredOnly)
        {
            gamesQuery = gamesQuery.Where(game => game.IsFeatured);
        }

        if (!string.IsNullOrWhiteSpace(category) &&
            !string.Equals(category.Trim(), "Todos", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedCategory = category.Trim();
            gamesQuery = gamesQuery.Where(game => game.Category == normalizedCategory);
        }

        if (!string.IsNullOrWhiteSpace(platform))
        {
            gamesQuery = platform.Trim().ToLowerInvariant() switch
            {
                "webgl" => gamesQuery.Where(game => game.SupportsWebGl),
                "windows" or "pc" => gamesQuery.Where(game => game.SupportsWindows),
                "mobile" => gamesQuery.Where(game => game.SupportsMobile),
                _ => gamesQuery
            };
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            gamesQuery = gamesQuery.Where(game =>
                game.Name.Contains(term) ||
                (game.Tagline != null && game.Tagline.Contains(term)) ||
                game.Category.Contains(term));
        }

        var games = await gamesQuery
            .OrderByDescending(game => game.IsFeatured)
            .ThenBy(game => game.Name)
            .Take(60)
            .ToListAsync(cancellationToken);

        return await BuildGameCardsAsync(games, viewerUserId, cancellationToken);
    }

    public async Task<StoreGameDetailResponse?> GetGameDetailAsync(
        Guid? viewerUserId,
        string slug,
        CancellationToken cancellationToken)
    {
        var normalizedSlug = slug.Trim();
        var game = await dbContext.Games
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entry => entry.Slug == normalizedSlug && entry.Status == GameStatus.Published,
                cancellationToken);
        if (game is null)
        {
            return null;
        }

        StudioSummaryResponse? studio = null;
        if (game.StudioId.HasValue)
        {
            studio = await dbContext.Studios
                .AsNoTracking()
                .Where(entry => entry.Id == game.StudioId.Value)
                .Select(entry => new StudioSummaryResponse(
                    entry.Id,
                    entry.Name,
                    entry.Slug,
                    entry.LogoUrl,
                    entry.IsVerified))
                .SingleOrDefaultAsync(cancellationToken);
        }

        var isOwned = false;
        var isFavorite = false;
        var isWishlisted = false;
        if (viewerUserId.HasValue)
        {
            var entitlement = await dbContext.GameEntitlements
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    entry => entry.UserId == viewerUserId.Value && entry.GameId == game.Id,
                    cancellationToken);
            if (entitlement is not null)
            {
                isOwned = true;
                isFavorite = entitlement.IsFavorite;
            }
            else if (_deliveryOptions.SandboxTestModeEnabled &&
                     string.Equals(game.Slug, "dash-and-crash", StringComparison.OrdinalIgnoreCase))
            {
                isOwned = true;
            }

            isWishlisted = await dbContext.WishlistItems
                .AsNoTracking()
                .AnyAsync(
                    entry => entry.UserId == viewerUserId.Value && entry.GameId == game.Id,
                    cancellationToken);
        }

        var cdnReady = !string.IsNullOrWhiteSpace(_deliveryOptions.CdnBaseUrl) &&
                       !string.IsNullOrWhiteSpace(_deliveryOptions.CdnTokenAuthKey);
        _deliveryOptions.Builds.TryGetValue(game.Slug, out var buildOptions);
        var webGlAvailable = cdnReady &&
                             buildOptions is not null &&
                             !string.IsNullOrWhiteSpace(buildOptions.WebGlDirectoryPath);
        var windowsAvailable = cdnReady &&
                               buildOptions is not null &&
                               !string.IsNullOrWhiteSpace(buildOptions.WindowsObjectPath);

        return new StoreGameDetailResponse(
            game.Slug,
            game.Name,
            game.Tagline,
            game.Description,
            game.Category,
            game.PriceCents,
            game.DiscountPercent,
            game.IconUrl,
            game.BannerUrl,
            game.TrailerUrl,
            game.ScreenshotsJson,
            game.MinRequirementsJson,
            game.RecRequirementsJson,
            game.LatestVersion,
            game.ChangelogJson,
            game.ReleaseDateUtc.HasValue ? AsUtcOffset(game.ReleaseDateUtc.Value) : null,
            game.SupportsWebGl,
            game.SupportsWindows,
            game.SupportsMobile,
            isOwned,
            isWishlisted,
            isFavorite,
            webGlAvailable,
            windowsAvailable,
            studio);
    }

    public async Task<StudioDetailResponse?> GetStudioDetailAsync(
        Guid? viewerUserId,
        string slug,
        string? query,
        CancellationToken cancellationToken)
    {
        var normalizedSlug = slug.Trim();
        var studio = await dbContext.Studios
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Slug == normalizedSlug, cancellationToken);
        if (studio is null)
        {
            return null;
        }

        var followerCount = await dbContext.StudioFollowers
            .AsNoTracking()
            .CountAsync(entry => entry.StudioId == studio.Id, cancellationToken);
        var isFollowing = viewerUserId.HasValue && await dbContext.StudioFollowers
            .AsNoTracking()
            .AnyAsync(
                entry => entry.StudioId == studio.Id && entry.UserId == viewerUserId.Value,
                cancellationToken);

        var studioGamesQuery = dbContext.Games
            .AsNoTracking()
            .Where(game => game.StudioId == studio.Id && game.Status == GameStatus.Published);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            studioGamesQuery = studioGamesQuery.Where(game =>
                game.Name.Contains(term) ||
                (game.Tagline != null && game.Tagline.Contains(term)));
        }

        var studioGames = await studioGamesQuery
            .OrderByDescending(game => game.IsFeatured)
            .ThenBy(game => game.Name)
            .ToListAsync(cancellationToken);

        var cards = await BuildGameCardsAsync(studioGames, viewerUserId, cancellationToken);
        return new StudioDetailResponse(
            studio.Id,
            studio.Name,
            studio.Slug,
            studio.Description,
            studio.LogoUrl,
            studio.BannerUrl,
            studio.WebsiteUrl,
            studio.IsVerified,
            followerCount,
            isFollowing,
            cards);
    }

    public async Task<bool> FollowStudioAsync(
        Guid userId,
        string slug,
        CancellationToken cancellationToken)
    {
        var studioId = await dbContext.Studios
            .AsNoTracking()
            .Where(entry => entry.Slug == slug.Trim())
            .Select(entry => (Guid?)entry.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!studioId.HasValue)
        {
            return false;
        }

        var exists = await dbContext.StudioFollowers
            .AsNoTracking()
            .AnyAsync(
                entry => entry.UserId == userId && entry.StudioId == studioId.Value,
                cancellationToken);
        if (exists)
        {
            return true;
        }

        dbContext.StudioFollowers.Add(new StudioFollower
        {
            UserId = userId,
            StudioId = studioId.Value,
            FollowedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Ignore race if follower record was created concurrently.
        }

        return true;
    }

    public async Task<bool> UnfollowStudioAsync(
        Guid userId,
        string slug,
        CancellationToken cancellationToken)
    {
        var studioId = await dbContext.Studios
            .AsNoTracking()
            .Where(entry => entry.Slug == slug.Trim())
            .Select(entry => (Guid?)entry.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!studioId.HasValue)
        {
            return false;
        }

        await dbContext.StudioFollowers
            .Where(entry => entry.UserId == userId && entry.StudioId == studioId.Value)
            .ExecuteDeleteAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<WishlistItemResponse>> GetWishlistAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from item in dbContext.WishlistItems.AsNoTracking()
            join game in dbContext.Games.AsNoTracking() on item.GameId equals game.Id
            where item.UserId == userId && game.Status == GameStatus.Published
            orderby item.AddedAtUtc descending
            select new
            {
                game.Slug,
                game.Name,
                game.Tagline,
                game.IconUrl,
                game.PriceCents,
                game.DiscountPercent,
                item.NotifyOnDiscount,
                game.SupportsWebGl,
                item.AddedAtUtc
            }).ToListAsync(cancellationToken);

        return rows.Select(row => new WishlistItemResponse(
                row.Slug,
                row.Name,
                row.Tagline,
                row.IconUrl,
                row.PriceCents,
                row.DiscountPercent,
                row.NotifyOnDiscount,
                row.SupportsWebGl,
                AsUtcOffset(row.AddedAtUtc)))
            .ToArray();
    }

    public async Task<bool> UpsertWishlistAsync(
        Guid userId,
        string slug,
        bool notifyOnDiscount,
        CancellationToken cancellationToken)
    {
        var gameId = await dbContext.Games
            .AsNoTracking()
            .Where(entry => entry.Slug == slug.Trim() && entry.Status == GameStatus.Published)
            .Select(entry => (Guid?)entry.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!gameId.HasValue)
        {
            return false;
        }

        var existing = await dbContext.WishlistItems
            .SingleOrDefaultAsync(
                entry => entry.UserId == userId && entry.GameId == gameId.Value,
                cancellationToken);
        if (existing is not null)
        {
            existing.NotifyOnDiscount = notifyOnDiscount;
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }

        dbContext.WishlistItems.Add(new WishlistItem
        {
            UserId = userId,
            GameId = gameId.Value,
            NotifyOnDiscount = notifyOnDiscount,
            AddedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await dbContext.WishlistItems
                .Where(entry => entry.UserId == userId && entry.GameId == gameId.Value)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(entry => entry.NotifyOnDiscount, notifyOnDiscount),
                    cancellationToken);
        }

        return true;
    }

    public async Task<bool> RemoveFromWishlistAsync(
        Guid userId,
        string slug,
        CancellationToken cancellationToken)
    {
        var gameId = await dbContext.Games
            .AsNoTracking()
            .Where(entry => entry.Slug == slug.Trim())
            .Select(entry => (Guid?)entry.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!gameId.HasValue)
        {
            return false;
        }

        await dbContext.WishlistItems
            .Where(entry => entry.UserId == userId && entry.GameId == gameId.Value)
            .ExecuteDeleteAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SetFavoriteGameAsync(
        Guid userId,
        string slug,
        bool isFavorite,
        CancellationToken cancellationToken)
    {
        var gameId = await dbContext.Games
            .AsNoTracking()
            .Where(entry => entry.Slug == slug.Trim() && entry.Status == GameStatus.Published)
            .Select(entry => (Guid?)entry.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!gameId.HasValue)
        {
            return false;
        }

        var updated = await dbContext.GameEntitlements
            .Where(entry => entry.UserId == userId && entry.GameId == gameId.Value)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(entry => entry.IsFavorite, isFavorite),
                cancellationToken);
        return updated > 0;
    }

    public async Task<IReadOnlyList<PlatformAchievementResponse>> GetPlatformAchievementsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var definitions = await dbContext.PlatformAchievements
            .AsNoTracking()
            .Where(entry => entry.Status == AchievementStatus.Active)
            .OrderBy(entry => entry.Points)
            .ThenBy(entry => entry.Name)
            .ToListAsync(cancellationToken);

        var progressById = await dbContext.UserPlatformAchievements
            .AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .ToDictionaryAsync(entry => entry.PlatformAchievementId, cancellationToken);

        return definitions.Select(definition =>
        {
            progressById.TryGetValue(definition.Id, out var progress);
            return new PlatformAchievementResponse(
                definition.Code,
                definition.Name,
                definition.Description,
                definition.BadgeIconKey,
                definition.Points,
                definition.TargetProgress,
                progress?.ProgressCurrent ?? 0,
                progress?.CompletedAtUtc.HasValue == true
                    ? AsUtcOffset(progress.CompletedAtUtc.Value)
                    : null);
        }).ToArray();
    }

    public async Task<NotificationFeedResponse> GetNotificationsAsync(
        Guid userId,
        int limit,
        CancellationToken cancellationToken)
    {
        var clampedLimit = Math.Clamp(limit, 1, 50);
        var unreadCount = await dbContext.UserNotifications
            .AsNoTracking()
            .CountAsync(entry => entry.UserId == userId && entry.ReadAtUtc == null, cancellationToken);

        var items = await dbContext.UserNotifications
            .AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .OrderByDescending(entry => entry.CreatedAtUtc)
            .Take(clampedLimit)
            .ToListAsync(cancellationToken);

        return new NotificationFeedResponse(
            unreadCount,
            items.Select(item => new NotificationResponse(
                    item.Id,
                    item.Type,
                    item.Title,
                    item.Body,
                    item.ActionPath,
                    item.ReadAtUtc.HasValue,
                    AsUtcOffset(item.CreatedAtUtc)))
                .ToArray());
    }

    public async Task<bool> MarkNotificationReadAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        var readAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var updated = await dbContext.UserNotifications
            .Where(entry => entry.Id == notificationId && entry.UserId == userId && entry.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(entry => entry.ReadAtUtc, readAtUtc),
                cancellationToken);
        if (updated > 0)
        {
            return true;
        }

        return await dbContext.UserNotifications
            .AsNoTracking()
            .AnyAsync(entry => entry.Id == notificationId && entry.UserId == userId, cancellationToken);
    }

    public async Task<int> MarkAllNotificationsReadAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var readAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        return await dbContext.UserNotifications
            .Where(entry => entry.UserId == userId && entry.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(entry => entry.ReadAtUtc, readAtUtc),
                cancellationToken);
    }

    public async Task<StoreCheckoutOutcome> CheckoutGamesAsync(
        Guid userId,
        IReadOnlyList<string> gameSlugs,
        string? paymentMethod,
        CancellationToken cancellationToken)
    {
        var normalizedSlugs = gameSlugs
            .Where(slug => !string.IsNullOrWhiteSpace(slug))
            .Select(slug => slug.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToArray();

        if (normalizedSlugs.Length == 0)
        {
            return new StoreCheckoutOutcome(
                StoreCheckoutStatus.EmptySelection,
                ErrorMessage: "Selecione ao menos um jogo para concluir o pedido.");
        }

        var games = await dbContext.Games
            .AsNoTracking()
            .Where(entry => normalizedSlugs.Contains(entry.Slug) && entry.Status == GameStatus.Published)
            .Select(entry => new
            {
                entry.Id,
                entry.Slug,
                entry.Name,
                entry.PriceCents,
                entry.DiscountPercent
            })
            .ToListAsync(cancellationToken);

        if (games.Count != normalizedSlugs.Length)
        {
            return new StoreCheckoutOutcome(
                StoreCheckoutStatus.GameNotFound,
                ErrorMessage: "Um ou mais jogos selecionados não foram encontrados no catálogo publicado.");
        }

        var gameIds = games.Select(game => game.Id).ToArray();
        var existingOwnedIds = (await dbContext.GameEntitlements
                .AsNoTracking()
                .Where(entry => entry.UserId == userId && gameIds.Contains(entry.GameId))
                .Select(entry => entry.GameId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var totalCents = 0;
        foreach (var game in games)
        {
            if (existingOwnedIds.Contains(game.Id))
            {
                continue;
            }

            var effectivePriceCents = game.DiscountPercent > 0
                ? (int)Math.Round(game.PriceCents * (100 - Math.Clamp(game.DiscountPercent, 0, 100)) / 100.0)
                : game.PriceCents;

            totalCents += Math.Max(0, effectivePriceCents);
        }

        if (totalCents > 0)
        {
            return new StoreCheckoutOutcome(
                StoreCheckoutStatus.PaymentRequired,
                ErrorMessage:
                $"O valor total é R$ {totalCents / 100.0:0.00}. Itens pagos aguardam a integração do gateway de pagamentos; jogos gratuitos (R$ 0,00) são liberados sem exigir saldo.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var newlyGranted = 0;
        var newlyGrantedGameIds = new List<Guid>();

        foreach (var game in games)
        {
            if (existingOwnedIds.Contains(game.Id))
            {
                continue;
            }

            newlyGranted++;
            newlyGrantedGameIds.Add(game.Id);
            dbContext.GameEntitlements.Add(new GameEntitlement
            {
                UserId = userId,
                GameId = game.Id,
                GrantType = "StoreFree",
                GrantedAtUtc = nowUtc
            });

            dbContext.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                Type = NotificationType.System,
                Title = "Jogo liberado na Biblioteca",
                Body = $"{game.Name} (R$ 0,00) foi adicionado à sua conta ON FIRE e está pronto para jogar.",
                ActionPath = "/biblioteca",
                CreatedAtUtc = nowUtc
            });
        }

        if (newlyGranted > 0)
        {
            await dbContext.WishlistItems
                .Where(entry => entry.UserId == userId && newlyGrantedGameIds.Contains(entry.GameId))
                .ExecuteDeleteAsync(cancellationToken);

            await PlatformAchievementTracker.TryIncrementAsync(
                dbContext,
                userId,
                "ONFIRE_COLLECTOR",
                newlyGranted,
                nowUtc,
                cancellationToken);

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var acquiredSlugs = games.Select(game => game.Slug).ToArray();
        var message = newlyGranted > 0
            ? "Compra gratuita (R$ 0,00) confirmada! O jogo já está liberado na sua Biblioteca."
            : "Os jogos selecionados já estão liberados na sua Biblioteca.";

        return new StoreCheckoutOutcome(
            StoreCheckoutStatus.Succeeded,
            new StoreCheckoutResultResponse(
                Succeeded: true,
                PaymentSkipped: true,
                TotalCents: 0,
                AcquiredSlugs: acquiredSlugs,
                Message: message));
    }

    private async Task<IReadOnlyList<StoreGameCardResponse>> BuildGameCardsAsync(
        IReadOnlyList<Game> games,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (games.Count == 0)
        {
            return [];
        }

        var studioIds = games
            .Where(game => game.StudioId.HasValue)
            .Select(game => game.StudioId!.Value)
            .Distinct()
            .ToArray();

        var studiosById = studioIds.Length == 0
            ? new Dictionary<Guid, StudioSummaryResponse>()
            : await dbContext.Studios
                .AsNoTracking()
                .Where(studio => studioIds.Contains(studio.Id))
                .ToDictionaryAsync(
                    studio => studio.Id,
                    studio => new StudioSummaryResponse(
                        studio.Id,
                        studio.Name,
                        studio.Slug,
                        studio.LogoUrl,
                        studio.IsVerified),
                    cancellationToken);

        HashSet<Guid> ownedIds = [];
        HashSet<Guid> wishlistedIds = [];
        if (viewerUserId.HasValue)
        {
            var gameIds = games.Select(game => game.Id).ToArray();
            ownedIds = (await dbContext.GameEntitlements
                    .AsNoTracking()
                    .Where(entry => entry.UserId == viewerUserId.Value && gameIds.Contains(entry.GameId))
                    .Select(entry => entry.GameId)
                    .ToListAsync(cancellationToken))
                .ToHashSet();

            wishlistedIds = (await dbContext.WishlistItems
                    .AsNoTracking()
                    .Where(entry => entry.UserId == viewerUserId.Value && gameIds.Contains(entry.GameId))
                    .Select(entry => entry.GameId)
                    .ToListAsync(cancellationToken))
                .ToHashSet();
        }

        return games.Select(game =>
        {
            StudioSummaryResponse? studio = null;
            if (game.StudioId.HasValue)
            {
                studiosById.TryGetValue(game.StudioId.Value, out studio);
            }

            var isOwned = ownedIds.Contains(game.Id) ||
                          (viewerUserId.HasValue &&
                           _deliveryOptions.SandboxTestModeEnabled &&
                           string.Equals(game.Slug, "dash-and-crash", StringComparison.OrdinalIgnoreCase));

            return new StoreGameCardResponse(
                game.Slug,
                game.Name,
                game.Tagline,
                game.Category,
                game.PriceCents,
                game.DiscountPercent,
                game.IconUrl,
                game.BannerUrl,
                game.SupportsWebGl,
                game.SupportsWindows,
                game.SupportsMobile,
                game.IsFeatured,
                studio,
                isOwned,
                wishlistedIds.Contains(game.Id));
        }).ToArray();
    }

    public async Task<bool> SetGameFeaturedAsync(
        string slug,
        bool isFeatured,
        CancellationToken cancellationToken)
    {
        var normalizedSlug = slug.Trim();
        var updated = await dbContext.Games
            .Where(game => game.Slug == normalizedSlug && game.Status == GameStatus.Published)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(game => game.IsFeatured, isFeatured)
                    .SetProperty(game => game.UpdatedAtUtc, timeProvider.GetUtcNow().UtcDateTime),
                cancellationToken);

        return updated > 0;
    }

    private static DateTimeOffset AsUtcOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
