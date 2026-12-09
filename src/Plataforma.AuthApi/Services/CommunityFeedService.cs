using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Community feed: what is happening on the platform, built from what studios already publish — update notes,
/// releases, upcoming launches, promotions and new market items — newest first. Nothing is stored for it.
/// </summary>
public interface ICommunityFeedService
{
    Task<IReadOnlyList<CommunityPostResponse>> GetFeedAsync(string? gameSlug, int limit, CancellationToken cancellationToken);
}

public sealed class CommunityFeedService(PlatformDbContext database, TimeProvider timeProvider) : ICommunityFeedService
{
    /// <summary>Releases and new items older than this are no longer news.</summary>
    private static readonly TimeSpan NewsWindow = TimeSpan.FromDays(120);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<CommunityPostResponse>> GetFeedAsync(
        string? gameSlug,
        int limit,
        CancellationToken cancellationToken)
    {
        limit = Math.Clamp(limit, 1, 100);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var since = now - NewsWindow;

        var games = await database.Games.AsNoTracking()
            .Where(game => game.Status == GameStatus.Published)
            .Where(game => gameSlug == null || game.Slug == gameSlug)
            .Select(game => new GameRow(
                game.Id,
                game.Slug,
                game.Name,
                game.Tagline,
                game.IconUrl,
                game.BannerUrl,
                game.ChangelogJson,
                game.ReleaseDateUtc,
                game.CreatedAtUtc,
                game.PriceCents,
                game.DiscountPercent,
                game.DiscountStartsAtUtc,
                game.DiscountEndsAtUtc,
                game.StudioId))
            .ToListAsync(cancellationToken);
        if (games.Count == 0)
        {
            return [];
        }

        var studioIds = games.Where(game => game.StudioId != null).Select(game => game.StudioId!.Value).Distinct().ToList();
        var studios = await database.Studios.AsNoTracking()
            .Where(studio => studioIds.Contains(studio.Id))
            .ToDictionaryAsync(studio => studio.Id, studio => (studio.Name, studio.Slug, studio.LogoUrl), cancellationToken);

        var gameIds = games.Select(game => game.Id).ToList();
        var newItems = await database.GameItems.AsNoTracking()
            .Where(item => gameIds.Contains(item.GameId) && item.Status == GameItemStatus.Active && item.CreatedAtUtc >= since)
            .Select(item => new { item.GameId, item.Name, item.Rarity, item.ImageUrl, item.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        var posts = new List<CommunityPostResponse>();
        foreach (var game in games)
        {
            var studio = game.StudioId is { } studioId && studios.TryGetValue(studioId, out var found) ? found : default;
            CommunityPostResponse Post(string id, string kind, string title, string body, IReadOnlyList<string> highlights, string? image, DateTime at) =>
                new(id, kind, title, body, highlights, game.Slug, game.Name, game.IconUrl, image ?? game.BannerUrl,
                    studio.Name, studio.Slug, studio.LogoUrl, AsUtc(at));

            foreach (var entry in ReadChangelog(game.ChangelogJson))
            {
                var at = DateTime.TryParse(entry.Date, out var parsed) ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc) : game.CreatedAtUtc;
                posts.Add(Post(
                    $"update:{game.Slug}:{entry.Version}", "Update",
                    $"{game.Name} {entry.Version} chegou",
                    entry.Highlights.FirstOrDefault() ?? "Nova atualização disponível.",
                    entry.Highlights, null, at));
            }

            var releasedAt = game.ReleaseDateUtc ?? game.CreatedAtUtc;
            if (releasedAt > now)
            {
                posts.Add(Post(
                    $"upcoming:{game.Slug}", "Upcoming",
                    $"{game.Name} chega em {releasedAt:dd/MM}",
                    game.Tagline ?? "Um novo jogo está a caminho da ON FIRE.",
                    [], null, now.AddMinutes(-1)));
            }
            else if (releasedAt >= since)
            {
                posts.Add(Post(
                    $"launch:{game.Slug}", "Launch",
                    $"{game.Name} já está disponível",
                    game.Tagline ?? "Novo jogo na loja ON FIRE.",
                    [], null, releasedAt));
            }

            var saleActive = game.DiscountPercent > 0
                && (game.DiscountStartsAtUtc is null || game.DiscountStartsAtUtc <= now)
                && (game.DiscountEndsAtUtc is null || game.DiscountEndsAtUtc > now);
            if (saleActive)
            {
                var until = game.DiscountEndsAtUtc is { } end ? $" até {end:dd/MM}" : string.Empty;
                posts.Add(Post(
                    $"sale:{game.Slug}:{game.DiscountPercent}", "Sale",
                    $"{game.Name} com {game.DiscountPercent}% de desconto",
                    $"Aproveite a promoção{until}.",
                    [], null, game.DiscountStartsAtUtc ?? now.AddHours(-1)));
            }

            // New items arrive in batches: one post per game and day.
            foreach (var batch in newItems.Where(item => item.GameId == game.Id).GroupBy(item => item.CreatedAtUtc.Date))
            {
                var names = batch.OrderBy(item => item.Name).Select(item => $"{item.Name} ({item.Rarity})").ToList();
                posts.Add(Post(
                    $"items:{game.Slug}:{batch.Key:yyyyMMdd}", "Items",
                    names.Count == 1 ? $"Novo item no mercado: {batch.First().Name}" : $"{names.Count} itens novos de {game.Name}",
                    "Já disponíveis no mercado ON FIRE.",
                    names.Take(8).ToList(),
                    batch.Select(item => item.ImageUrl).FirstOrDefault(url => !string.IsNullOrWhiteSpace(url)),
                    batch.Max(item => item.CreatedAtUtc)));
            }
        }

        return posts.OrderByDescending(post => post.PublishedAtUtc).Take(limit).ToList();
    }

    private static List<ChangelogEntry> ReadChangelog(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<ChangelogEntry>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record GameRow(
        Guid Id,
        string Slug,
        string Name,
        string? Tagline,
        string? IconUrl,
        string? BannerUrl,
        string? ChangelogJson,
        DateTime? ReleaseDateUtc,
        DateTime CreatedAtUtc,
        int PriceCents,
        int DiscountPercent,
        DateTime? DiscountStartsAtUtc,
        DateTime? DiscountEndsAtUtc,
        Guid? StudioId);

    /// <summary>Same shape the studio dashboard writes: version, date and highlights.</summary>
    private sealed record ChangelogEntry(string Version, string Date, IReadOnlyList<string> Highlights);
}
