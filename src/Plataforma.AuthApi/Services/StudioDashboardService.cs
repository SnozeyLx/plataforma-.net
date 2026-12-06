using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Studio dashboard: members of a studio (and platform admins) manage price, promotions and update notes of
/// the studio's games, and see their sales numbers.
/// </summary>
public interface IStudioDashboardService
{
    Task<StudioDashboardResponse> GetDashboardAsync(Guid userId, bool isAdmin, CancellationToken cancellationToken);

    Task<ServiceResult<StudioDashboardGameResponse>> UpdatePricingAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        UpdateGamePricingRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<GamePriceChangeResponse>>> GetPriceHistoryAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        CancellationToken cancellationToken);

    Task<ServiceResult<PublishGameUpdateResponse>> PublishUpdateAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        PublishGameUpdateRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<StudioMemberResponse>> AddMemberAsync(
        Guid userId,
        bool isAdmin,
        string studioSlug,
        AddStudioMemberRequest request,
        CancellationToken cancellationToken);

    Task<ServiceResult<StorePageContent>> GetStorePageAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        CancellationToken cancellationToken);

    Task<ServiceResult<StorePageContent>> UpdateStorePageAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        StorePageContent request,
        CancellationToken cancellationToken);

    Task<ServiceResult<bool>> RemoveMemberAsync(
        Guid userId,
        bool isAdmin,
        string studioSlug,
        Guid memberUserId,
        CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed partial class StudioDashboardService(PlatformDbContext database, TimeProvider timeProvider)
    : IStudioDashboardService
{
    /// <summary>R$ 999,99: guards against typos (e.g. an extra zero) on the public price.</summary>
    public const int MaxPriceCents = 99_999;
    public const int MaxDiscountPercent = 95;
    public static readonly TimeSpan MaxPromotionLength = TimeSpan.FromDays(120);
    public const int MaxChangelogEntries = 30;
    public const int MaxHighlights = 20;
    public const int MaxHighlightLength = 200;
    private static readonly JsonSerializerOptions ChangelogJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<StudioDashboardResponse> GetDashboardAsync(
        Guid userId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var memberships = await database.StudioMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .ToDictionaryAsync(member => member.StudioId, member => member.Role, cancellationToken);

        var memberStudioIds = memberships.Keys.ToArray();
        var studios = await database.Studios.AsNoTracking()
            .Where(studio => isAdmin || memberStudioIds.Contains(studio.Id))
            .OrderBy(studio => studio.Name)
            .ToListAsync(cancellationToken);
        if (studios.Count == 0)
        {
            return new StudioDashboardResponse(isAdmin, []);
        }

        var studioIds = studios.Select(studio => studio.Id).ToArray();
        var games = await database.Games.AsNoTracking()
            .Where(game => game.StudioId.HasValue && studioIds.Contains(game.StudioId.Value) && game.Status != GameStatus.Archived)
            .OrderBy(game => game.Name)
            .ToListAsync(cancellationToken);
        var gameIds = games.Select(game => game.Id).ToArray();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var since = now.AddDays(-30);

        var entitlementStats = await database.GameEntitlements.AsNoTracking()
            .Where(entry => gameIds.Contains(entry.GameId))
            .GroupBy(entry => entry.GameId)
            .Select(group => new
            {
                GameId = group.Key,
                Owners = group.Count(),
                SalesTotal = group.Count(entry => entry.GrantType == WalletService.WalletPurchaseGrantType),
                Sales30 = group.Count(entry => entry.GrantType == WalletService.WalletPurchaseGrantType && entry.GrantedAtUtc >= since)
            })
            .ToDictionaryAsync(row => row.GameId, cancellationToken);
        var wishlists = await database.WishlistItems.AsNoTracking()
            .Where(item => gameIds.Contains(item.GameId))
            .GroupBy(item => item.GameId)
            .Select(group => new { GameId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.GameId, row => row.Count, cancellationToken);
        var reviews = await database.GameReviews.AsNoTracking()
            .Where(review => gameIds.Contains(review.GameId))
            .GroupBy(review => review.GameId)
            .Select(group => new { GameId = group.Key, Total = group.Count(), Positive = group.Count(r => r.IsRecommended) })
            .ToDictionaryAsync(row => row.GameId, cancellationToken);

        var members = await (
                from member in database.StudioMembers.AsNoTracking()
                join user in database.Users.AsNoTracking() on member.UserId equals user.Id
                where studioIds.Contains(member.StudioId)
                orderby member.AddedAtUtc
                select new { member.StudioId, member.UserId, user.PlayerName, member.Role, member.AddedAtUtc })
            .ToListAsync(cancellationToken);

        return new StudioDashboardResponse(isAdmin, studios.Select(studio =>
        {
            var role = memberships.TryGetValue(studio.Id, out var memberRole) ? memberRole : "Admin";
            var canManageMembers = isAdmin || role == StudioMember.OwnerRole;
            return new StudioDashboardStudioResponse(
                studio.Id,
                studio.Name,
                studio.Slug,
                role,
                canManageMembers,
                games.Where(game => game.StudioId == studio.Id).Select(game =>
                {
                    entitlementStats.TryGetValue(game.Id, out var stats);
                    reviews.TryGetValue(game.Id, out var review);
                    return ToGameResponse(
                        game,
                        now,
                        new StudioGameStatsResponse(
                            stats?.Sales30 ?? 0,
                            stats?.SalesTotal ?? 0,
                            stats?.Owners ?? 0,
                            wishlists.GetValueOrDefault(game.Id)),
                        GameCommunityService.BuildSummary(review?.Total ?? 0, review?.Positive ?? 0));
                }).ToArray(),
                canManageMembers
                    ? members.Where(m => m.StudioId == studio.Id)
                        .Select(m => new StudioMemberResponse(m.UserId, m.PlayerName ?? "Jogador", m.Role, AsUtc(m.AddedAtUtc)))
                        .ToArray()
                    : []);
        }).ToArray());
    }

    public async Task<ServiceResult<StudioDashboardGameResponse>> UpdatePricingAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        UpdateGamePricingRequest request,
        CancellationToken cancellationToken)
    {
        var game = await FindManageableGameAsync(userId, isAdmin, gameSlug, cancellationToken);
        if (game.Error is not null)
        {
            return ServiceResult<StudioDashboardGameResponse>.Fail(game.Error.Value.Status, game.Error.Value.Message);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var validation = ValidatePricing(request, now);
        if (validation is not null)
        {
            return ServiceResult<StudioDashboardGameResponse>.Fail(ServiceResultStatus.ValidationFailed, validation);
        }

        var entity = game.Game!;
        var wasActive = StorePricing.GetActiveDiscountPercent(
            entity.DiscountPercent, entity.DiscountStartsAtUtc, entity.DiscountEndsAtUtc, now);
        var hasDiscount = request.DiscountPercent > 0;
        entity.PriceCents = request.PriceCents;
        entity.DiscountPercent = hasDiscount ? request.DiscountPercent : 0;
        entity.DiscountStartsAtUtc = hasDiscount ? request.DiscountStartsAtUtc?.UtcDateTime : null;
        entity.DiscountEndsAtUtc = hasDiscount ? request.DiscountEndsAtUtc?.UtcDateTime : null;
        entity.UpdatedAtUtc = now;
        database.GamePriceChanges.Add(new GamePriceChange
        {
            GameId = entity.Id,
            ChangedByUserId = userId,
            PriceCents = entity.PriceCents,
            DiscountPercent = entity.DiscountPercent,
            DiscountStartsAtUtc = entity.DiscountStartsAtUtc,
            DiscountEndsAtUtc = entity.DiscountEndsAtUtc,
            ChangedAtUtc = now
        });

        // Players who asked to be warned about discounts hear about a promotion as soon as it is live.
        var activeNow = StorePricing.GetActiveDiscountPercent(
            entity.DiscountPercent, entity.DiscountStartsAtUtc, entity.DiscountEndsAtUtc, now);
        if (activeNow > wasActive && entity.PriceCents > 0)
        {
            var price = StorePricing.FormatBrl(StorePricing.GetEffectivePriceCents(entity.PriceCents, activeNow));
            var recipients = await database.WishlistItems.AsNoTracking()
                .Where(item => item.GameId == entity.Id && item.NotifyOnDiscount)
                .Where(item => !database.GameEntitlements.Any(e => e.GameId == entity.Id && e.UserId == item.UserId))
                .Select(item => item.UserId)
                .ToListAsync(cancellationToken);
            database.UserNotifications.AddRange(recipients.Select(recipient => new UserNotification
            {
                UserId = recipient,
                Type = NotificationType.WishlistDiscount,
                Title = $"{entity.Name} está em promoção!",
                Body = $"-{activeNow}% por {price}" + (entity.DiscountEndsAtUtc.HasValue
                    ? $" até {entity.DiscountEndsAtUtc.Value:dd/MM}."
                    : "."),
                ActionPath = $"/jogos/{entity.Slug}",
                CreatedAtUtc = now
            }));
        }

        await database.SaveChangesAsync(cancellationToken);
        var stats = await LoadStatsAsync(entity.Id, now, cancellationToken);
        return ServiceResult<StudioDashboardGameResponse>.Ok(ToGameResponse(entity, now, stats.Stats, stats.Reviews));
    }

    public async Task<ServiceResult<IReadOnlyList<GamePriceChangeResponse>>> GetPriceHistoryAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        var game = await FindManageableGameAsync(userId, isAdmin, gameSlug, cancellationToken);
        if (game.Error is not null)
        {
            return ServiceResult<IReadOnlyList<GamePriceChangeResponse>>.Fail(game.Error.Value.Status, game.Error.Value.Message);
        }

        var rows = await (
                from change in database.GamePriceChanges.AsNoTracking()
                join user in database.Users.AsNoTracking() on change.ChangedByUserId equals user.Id
                where change.GameId == game.Game!.Id
                orderby change.ChangedAtUtc descending
                select new { change, user.PlayerName })
            .Take(50)
            .ToListAsync(cancellationToken);
        return ServiceResult<IReadOnlyList<GamePriceChangeResponse>>.Ok(rows.Select(row => new GamePriceChangeResponse(
            row.change.PriceCents,
            row.change.DiscountPercent,
            AsUtcOrNull(row.change.DiscountStartsAtUtc),
            AsUtcOrNull(row.change.DiscountEndsAtUtc),
            row.PlayerName ?? "Jogador",
            AsUtc(row.change.ChangedAtUtc))).ToArray());
    }

    public async Task<ServiceResult<PublishGameUpdateResponse>> PublishUpdateAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        PublishGameUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var game = await FindManageableGameAsync(userId, isAdmin, gameSlug, cancellationToken);
        if (game.Error is not null)
        {
            return ServiceResult<PublishGameUpdateResponse>.Fail(game.Error.Value.Status, game.Error.Value.Message);
        }

        var version = request.Version?.Trim() ?? string.Empty;
        if (!VersionPattern().IsMatch(version))
        {
            return ServiceResult<PublishGameUpdateResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                "Use uma versão curta como v1.2 ou 1.2.3 (até 24 caracteres: letras, números, ponto e hífen).");
        }

        var highlights = (request.Highlights ?? [])
            .Select(line => line?.Trim() ?? string.Empty)
            .Where(line => line.Length > 0)
            .ToArray();
        if (highlights.Length == 0 || highlights.Length > MaxHighlights || highlights.Any(line => line.Length > MaxHighlightLength))
        {
            return ServiceResult<PublishGameUpdateResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"Informe de 1 a {MaxHighlights} novidades, com até {MaxHighlightLength} caracteres cada.");
        }

        var entity = game.Game!;
        var entries = ReadChangelog(entity.ChangelogJson);
        if (entries.Any(entry => string.Equals(entry.Version, version, StringComparison.OrdinalIgnoreCase)))
        {
            return ServiceResult<PublishGameUpdateResponse>.Fail(
                ServiceResultStatus.Conflict,
                $"A versão {version} já foi publicada. Use um número novo.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        entries.Insert(0, new ChangelogEntry(version, now.ToString("yyyy-MM-dd"), highlights));
        entity.ChangelogJson = JsonSerializer.Serialize(entries.Take(MaxChangelogEntries), ChangelogJsonOptions);
        entity.LatestVersion = version;
        entity.UpdatedAtUtc = now;

        var notified = 0;
        if (request.NotifyOwners && entity.Status == GameStatus.Published)
        {
            var owners = await database.GameEntitlements.AsNoTracking()
                .Where(entry => entry.GameId == entity.Id)
                .Select(entry => entry.UserId)
                .ToListAsync(cancellationToken);
            database.UserNotifications.AddRange(owners.Select(owner => new UserNotification
            {
                UserId = owner,
                Type = NotificationType.System,
                Title = $"{entity.Name} {version} disponível",
                Body = highlights[0],
                ActionPath = $"/jogos/{entity.Slug}",
                CreatedAtUtc = now
            }));
            notified = owners.Count;
        }

        await database.SaveChangesAsync(cancellationToken);
        return ServiceResult<PublishGameUpdateResponse>.Ok(
            new PublishGameUpdateResponse(version, entity.ChangelogJson, notified));
    }

    public async Task<ServiceResult<StudioMemberResponse>> AddMemberAsync(
        Guid userId,
        bool isAdmin,
        string studioSlug,
        AddStudioMemberRequest request,
        CancellationToken cancellationToken)
    {
        var studio = await FindStudioForMemberManagementAsync(userId, isAdmin, studioSlug, cancellationToken);
        if (studio.Error is not null)
        {
            return ServiceResult<StudioMemberResponse>.Fail(studio.Error.Value.Status, studio.Error.Value.Message);
        }

        var role = string.Equals(request.Role, StudioMember.OwnerRole, StringComparison.OrdinalIgnoreCase)
            ? StudioMember.OwnerRole
            : StudioMember.EditorRole;
        var normalized = (request.PlayerName ?? string.Empty).Trim().ToUpperInvariant();
        var target = normalized.Length == 0
            ? null
            : await database.Users.AsNoTracking()
                .Where(user => user.NormalizedPlayerName == normalized && user.DeactivatedAtUtc == null)
                .Select(user => new { user.Id, user.PlayerName })
                .FirstOrDefaultAsync(cancellationToken);
        if (target is null)
        {
            return ServiceResult<StudioMemberResponse>.Fail(ServiceResultStatus.NotFound, "Jogador não encontrado.");
        }

        var existing = await database.StudioMembers
            .FirstOrDefaultAsync(m => m.StudioId == studio.StudioId && m.UserId == target.Id, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (existing is null)
        {
            existing = new StudioMember { StudioId = studio.StudioId, UserId = target.Id, Role = role, AddedAtUtc = now };
            database.StudioMembers.Add(existing);
        }
        else
        {
            existing.Role = role;
        }

        database.UserNotifications.Add(new UserNotification
        {
            UserId = target.Id,
            Type = NotificationType.System,
            Title = $"Você agora faz parte da {studio.Name}",
            Body = "Acesse o painel da produtora para gerenciar preços, promoções e atualizações.",
            ActionPath = "/painel-produtora",
            CreatedAtUtc = now
        });
        await database.SaveChangesAsync(cancellationToken);
        return ServiceResult<StudioMemberResponse>.Ok(
            new StudioMemberResponse(target.Id, target.PlayerName ?? "Jogador", existing.Role, AsUtc(existing.AddedAtUtc)));
    }

    public async Task<ServiceResult<bool>> RemoveMemberAsync(
        Guid userId,
        bool isAdmin,
        string studioSlug,
        Guid memberUserId,
        CancellationToken cancellationToken)
    {
        var studio = await FindStudioForMemberManagementAsync(userId, isAdmin, studioSlug, cancellationToken);
        if (studio.Error is not null)
        {
            return ServiceResult<bool>.Fail(studio.Error.Value.Status, studio.Error.Value.Message);
        }

        var members = await database.StudioMembers
            .Where(m => m.StudioId == studio.StudioId)
            .ToListAsync(cancellationToken);
        var target = members.FirstOrDefault(m => m.UserId == memberUserId);
        if (target is null)
        {
            return ServiceResult<bool>.Fail(ServiceResultStatus.NotFound, "Membro não encontrado.");
        }

        if (target.Role == StudioMember.OwnerRole && members.Count(m => m.Role == StudioMember.OwnerRole) == 1 && !isAdmin)
        {
            return ServiceResult<bool>.Fail(
                ServiceResultStatus.Conflict,
                "A produtora precisa de pelo menos um responsável. Adicione outro antes de remover este.");
        }

        database.StudioMembers.Remove(target);
        await database.SaveChangesAsync(cancellationToken);
        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Returns a validation message, or null when the pricing request is acceptable.</summary>
    public static string? ValidatePricing(UpdateGamePricingRequest request, DateTime nowUtc)
    {
        if (request.PriceCents < 0 || request.PriceCents > MaxPriceCents)
        {
            return $"O preço deve ficar entre R$ 0,00 e {StorePricing.FormatBrl(MaxPriceCents)}.";
        }

        if (request.DiscountPercent < 0 || request.DiscountPercent > MaxDiscountPercent)
        {
            return $"O desconto deve ficar entre 0% e {MaxDiscountPercent}%.";
        }

        if (request.DiscountPercent == 0)
        {
            return null;
        }

        if (request.PriceCents == 0)
        {
            return "Jogos gratuitos não podem ter promoção.";
        }

        var start = request.DiscountStartsAtUtc?.UtcDateTime ?? nowUtc;
        if (request.DiscountEndsAtUtc is { } endsAt)
        {
            var end = endsAt.UtcDateTime;
            if (end <= nowUtc)
            {
                return "O fim da promoção precisa ser no futuro.";
            }

            if (end <= start)
            {
                return "O fim da promoção precisa ser depois do início.";
            }

            if (end - start > MaxPromotionLength)
            {
                return $"Uma promoção pode durar no máximo {MaxPromotionLength.TotalDays:0} dias.";
            }
        }

        if (start > nowUtc.AddDays(180))
        {
            return "Agende promoções com até 180 dias de antecedência.";
        }

        return null;
    }

    private async Task<(StudioGameStatsResponse Stats, GameReviewSummaryResponse Reviews)> LoadStatsAsync(
        Guid gameId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var since = now.AddDays(-30);
        var entitlements = database.GameEntitlements.AsNoTracking().Where(entry => entry.GameId == gameId);
        var owners = await entitlements.CountAsync(cancellationToken);
        var salesTotal = await entitlements.CountAsync(e => e.GrantType == WalletService.WalletPurchaseGrantType, cancellationToken);
        var sales30 = await entitlements.CountAsync(
            e => e.GrantType == WalletService.WalletPurchaseGrantType && e.GrantedAtUtc >= since,
            cancellationToken);
        var wishlists = await database.WishlistItems.CountAsync(item => item.GameId == gameId, cancellationToken);
        var reviews = database.GameReviews.AsNoTracking().Where(review => review.GameId == gameId);
        var total = await reviews.CountAsync(cancellationToken);
        var positive = await reviews.CountAsync(review => review.IsRecommended, cancellationToken);
        return (new StudioGameStatsResponse(sales30, salesTotal, owners, wishlists), GameCommunityService.BuildSummary(total, positive));
    }

    private async Task<(Game? Game, (ServiceResultStatus Status, string Message)? Error)> FindManageableGameAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        var normalized = gameSlug.Trim();
        var game = await database.Games.FirstOrDefaultAsync(g => g.Slug == normalized, cancellationToken);
        if (game is null)
        {
            return (null, (ServiceResultStatus.NotFound, "Jogo não encontrado."));
        }

        if (isAdmin)
        {
            return (game, null);
        }

        var isMember = game.StudioId.HasValue && await database.StudioMembers
            .AnyAsync(m => m.StudioId == game.StudioId.Value && m.UserId == userId, cancellationToken);
        return isMember
            ? (game, null)
            : (null, (ServiceResultStatus.Forbidden, "Você não faz parte da produtora deste jogo."));
    }

    private async Task<(Guid StudioId, string Name, (ServiceResultStatus Status, string Message)? Error)> FindStudioForMemberManagementAsync(
        Guid userId,
        bool isAdmin,
        string studioSlug,
        CancellationToken cancellationToken)
    {
        var normalized = studioSlug.Trim();
        var studio = await database.Studios.AsNoTracking()
            .Where(s => s.Slug == normalized)
            .Select(s => new { s.Id, s.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (studio is null)
        {
            return (Guid.Empty, string.Empty, (ServiceResultStatus.NotFound, "Produtora não encontrada."));
        }

        if (!isAdmin && !await database.StudioMembers.AnyAsync(
                m => m.StudioId == studio.Id && m.UserId == userId && m.Role == StudioMember.OwnerRole,
                cancellationToken))
        {
            return (studio.Id, studio.Name, (ServiceResultStatus.Forbidden, "Só responsáveis da produtora gerenciam a equipe."));
        }

        return (studio.Id, studio.Name, null);
    }

    private static StudioDashboardGameResponse ToGameResponse(
        Game game,
        DateTime now,
        StudioGameStatsResponse stats,
        GameReviewSummaryResponse reviews)
    {
        var active = StorePricing.GetActiveDiscountPercent(game.DiscountPercent, game.DiscountStartsAtUtc, game.DiscountEndsAtUtc, now);
        return new StudioDashboardGameResponse(
            game.Slug,
            game.Name,
            game.IconUrl,
            game.Status.ToString(),
            game.PriceCents,
            game.DiscountPercent,
            AsUtcOrNull(game.DiscountStartsAtUtc),
            AsUtcOrNull(game.DiscountEndsAtUtc),
            active,
            StorePricing.GetEffectivePriceCents(game.PriceCents, active),
            game.LatestVersion,
            game.ChangelogJson,
            stats,
            reviews);
    }

    private static List<ChangelogEntry> ReadChangelog(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<ChangelogEntry>>(json, ChangelogJsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? AsUtcOrNull(DateTime? value) => value.HasValue ? AsUtc(value.Value) : null;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9.\\-]{0,23}$")]
    private static partial Regex VersionPattern();

    /// <summary>Same shape the store's patch notes modal reads: version, date and highlights.</summary>
    private sealed record ChangelogEntry(string Version, string Date, IReadOnlyList<string> Highlights);
}
