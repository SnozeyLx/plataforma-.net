using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Services;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class CommunityFeedServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task Feed_TurnsStudioPublicationsIntoPosts_NewestFirst_AndHidesDrafts()
    {
        using var database = new TestDatabase();
        var pokerId = await database.AddGameAsync("poker-party", 2990, discountPercent: 30);
        var dashId = await database.AddGameAsync("dash-and-crash", 0);
        var draftId = await database.AddGameAsync("segredo", 0);
        await database.AddItemAsync(pokerId, "uivo", 1500, Now.UtcDateTime.AddDays(-2));

        await using (var context = database.CreateContext())
        {
            var poker = await context.Games.SingleAsync(game => game.Id == pokerId);
            poker.ReleaseDateUtc = Now.UtcDateTime.AddDays(-400);
            poker.ChangelogJson = """[{"version":"1.2.0","date":"2026-12-07","highlights":["Buraco chegou","Mesa nova"]}]""";
            var dash = await context.Games.SingleAsync(game => game.Id == dashId);
            dash.ReleaseDateUtc = Now.UtcDateTime.AddDays(10);
            var draft = await context.Games.SingleAsync(game => game.Id == draftId);
            draft.Status = GameStatus.Draft;
            draft.ChangelogJson = """[{"version":"0.1","date":"2026-12-08","highlights":["Não devia aparecer"]}]""";
            await context.SaveChangesAsync();
        }

        await using var readContext = database.CreateContext();
        var feed = await new CommunityFeedService(readContext, new ManualTimeProvider(Now)).GetFeedAsync(null, 40, default);

        var kinds = feed.Select(post => $"{post.Kind}:{post.GameSlug}").ToList();
        CollectionAssert.Contains(kinds, "Update:poker-party");
        CollectionAssert.Contains(kinds, "Sale:poker-party");
        CollectionAssert.Contains(kinds, "Items:poker-party");
        CollectionAssert.Contains(kinds, "Upcoming:dash-and-crash");
        CollectionAssert.DoesNotContain(kinds, "Launch:poker-party", "released over 120 days ago: no longer news");
        Assert.IsFalse(feed.Any(post => post.GameSlug == "segredo"), "drafts stay hidden");
        Assert.AreEqual("Buraco chegou", feed.Single(post => post.Kind == "Update").Body);
        CollectionAssert.AreEqual(
            feed.OrderByDescending(post => post.PublishedAtUtc).Select(post => post.Id).ToList(),
            feed.Select(post => post.Id).ToList());

        var onlyDash = await new CommunityFeedService(readContext, new ManualTimeProvider(Now)).GetFeedAsync("dash-and-crash", 40, default);
        Assert.IsTrue(onlyDash.All(post => post.GameSlug == "dash-and-crash"));
    }
}
