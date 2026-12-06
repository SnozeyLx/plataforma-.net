using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Services;
using Plataforma.Database.Entities;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

/// <summary>Repeated or parallel requests on achievements, free checkout and chat leave exactly one effect.</summary>
[TestClass]
public sealed class ConcurrencyGuardsTests
{
    private const string AchievementCode = "TEST_MILESTONE";
    private const int AchievementPoints = 150;
    private TestDatabase database = null!;
    private ManualTimeProvider clock = null!;
    private Guid ana;
    private Guid bia;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        database = new TestDatabase();
        clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        ana = await database.AddUserAsync("ana");
        bia = await database.AddUserAsync("bia");
        await using var context = database.CreateContext();
        context.PlatformAchievements.Add(new PlatformAchievement
        {
            Code = AchievementCode,
            Name = "Teste",
            Points = AchievementPoints,
            TargetProgress = 5,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        });
        await context.SaveChangesAsync();
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    // ---------- Achievements ----------

    [TestMethod]
    public async Task Achievement_ProgressAddsUpAndAwardsXpOnce()
    {
        await IncrementAsync(2);
        await IncrementAsync(2);
        await IncrementAsync(2); // crosses the target
        await IncrementAsync(2); // already complete: nothing more

        var (progress, completed, experience, level) = await AchievementStateAsync();
        Assert.AreEqual(5, progress);
        Assert.IsTrue(completed);
        Assert.AreEqual(AchievementPoints, experience);
        Assert.AreEqual(2, level);
    }

    [TestMethod]
    public async Task Achievement_ParallelIncrements_AreAllCountedAndXpIsAwardedOnce()
    {
        TestDatabase.RequireMySqlForConcurrency();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => IncrementAsync(1))));
        var (partial, partialCompleted, _, _) = await AchievementStateAsync();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => IncrementAsync(1))));

        var (progress, completed, experience, level) = await AchievementStateAsync();
        Assert.AreEqual(4, partial);
        Assert.IsFalse(partialCompleted);
        Assert.AreEqual(5, progress);
        Assert.IsTrue(completed);
        Assert.AreEqual(AchievementPoints, experience);
        Assert.AreEqual(2, level);
    }

    private async Task IncrementAsync(long by)
    {
        await using var context = database.CreateContext();
        await PlatformAchievementTracker.TryIncrementAsync(context, ana, AchievementCode, by, clock.GetUtcNow().UtcDateTime, default);
    }

    private async Task<(long Progress, bool Completed, long Experience, int Level)> AchievementStateAsync()
    {
        await using var context = database.CreateContext();
        var progress = await context.UserPlatformAchievements.AsNoTracking().SingleAsync(entry => entry.UserId == ana);
        var user = await context.Users.AsNoTracking().SingleAsync(entry => entry.Id == ana);
        return (progress.ProgressCurrent, progress.CompletedAtUtc is not null, user.PlatformExperience, user.PlatformLevel);
    }

    // ---------- Free checkout ----------

    [TestMethod]
    public async Task FreeCheckout_ParallelClicks_AllSucceedWithOneGrant()
    {
        TestDatabase.RequireMySqlForConcurrency();
        var freeGame = await database.AddGameAsync("jogo-gratis", 0);
        var otherFreeGame = await database.AddGameAsync("outro-gratis", 0);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => Task.Run(async () =>
        {
            await using var context = database.CreateContext();
            var service = new StoreCatalogService(context, OptionsFactory.Create(new GameDeliveryOptions()), clock);
            // Half the clicks carry both games, so a losing request still has one game left to grant.
            string[] slugs = i % 2 == 0 ? ["jogo-gratis"] : ["jogo-gratis", "outro-gratis"];
            return await service.CheckoutGamesAsync(ana, slugs, null, default);
        })));

        Assert.IsTrue(outcomes.All(outcome => outcome.Status == StoreCheckoutStatus.Succeeded));
        await using var check = database.CreateContext();
        Assert.AreEqual(1, await check.GameEntitlements.CountAsync(entry => entry.UserId == ana && entry.GameId == freeGame));
        Assert.AreEqual(1, await check.GameEntitlements.CountAsync(entry => entry.UserId == ana && entry.GameId == otherFreeGame));
    }

    // ---------- Chat ----------

    [TestMethod]
    public async Task Chat_SameMessageResentRightAway_IsStoredOnce()
    {
        await BefriendAsync();

        var first = await SendAsync("bora jogar?");
        var resent = await SendAsync("bora jogar?");
        clock.Advance(FriendChatService.RepeatWindow);
        var later = await SendAsync("bora jogar?");

        Assert.IsFalse(first.IsRepeat);
        Assert.IsTrue(resent.IsRepeat);
        Assert.AreEqual(first.Message!.MessageId, resent.Message!.MessageId);
        Assert.IsFalse(later.IsRepeat);
        await using var context = database.CreateContext();
        Assert.AreEqual(2, await context.FriendMessages.CountAsync());
    }

    [TestMethod]
    public async Task Conversations_ShowTheLastMessageAndUnreadCountPerFriend()
    {
        await BefriendAsync();
        var caio = await database.AddUserAsync("caio");
        await using (var context = database.CreateContext())
        {
            context.FriendConnections.Add(new FriendConnection
            {
                LowerUserId = ana.CompareTo(caio) < 0 ? ana : caio,
                UpperUserId = ana.CompareTo(caio) < 0 ? caio : ana,
                RequesterUserId = caio,
                RecipientUserId = ana,
                Status = FriendConnectionStatus.Accepted,
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            });
            var t = clock.GetUtcNow().UtcDateTime;
            context.FriendMessages.AddRange(
                new FriendMessage { SenderUserId = bia, RecipientUserId = ana, Content = "oi", CreatedAtUtc = t.AddMinutes(-30) },
                new FriendMessage { SenderUserId = bia, RecipientUserId = ana, Content = "tá aí?", CreatedAtUtc = t.AddMinutes(-20) },
                new FriendMessage { SenderUserId = ana, RecipientUserId = bia, Content = "tô sim", CreatedAtUtc = t.AddMinutes(-10) },
                new FriendMessage { SenderUserId = caio, RecipientUserId = ana, Content = "lido", CreatedAtUtc = t.AddMinutes(-50), ReadAtUtc = t },
                new FriendMessage { SenderUserId = caio, RecipientUserId = ana, Content = "bora?", CreatedAtUtc = t.AddMinutes(-5) },
                // Someone else's conversation must not leak in.
                new FriendMessage { SenderUserId = bia, RecipientUserId = caio, Content = "segredo", CreatedAtUtc = t });
            await context.SaveChangesAsync();
        }

        IReadOnlyList<Plataforma.AuthApi.Contracts.ChatConversationSummaryResponse> conversations;
        await using (var context = database.CreateContext())
        {
            conversations = await new FriendChatService(context, clock, new PlayerPresenceTracker()).GetConversationsAsync(ana, default);
        }

        Assert.HasCount(2, conversations);
        var withCaio = conversations[0];
        var withBia = conversations[1];
        Assert.AreEqual(caio, withCaio.FriendUserId);
        Assert.AreEqual("bora?", withCaio.LastMessageContent);
        Assert.AreEqual(1, withCaio.UnreadCount);
        Assert.AreEqual(bia, withBia.FriendUserId);
        Assert.AreEqual("tô sim", withBia.LastMessageContent);
        Assert.AreEqual(ana, withBia.LastMessageSenderUserId);
        Assert.AreEqual(2, withBia.UnreadCount);
    }

    private async Task BefriendAsync()
    {
        await using var context = database.CreateContext();
        context.FriendConnections.Add(new FriendConnection
        {
            LowerUserId = ana.CompareTo(bia) < 0 ? ana : bia,
            UpperUserId = ana.CompareTo(bia) < 0 ? bia : ana,
            RequesterUserId = ana,
            RecipientUserId = bia,
            Status = FriendConnectionStatus.Accepted,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        });
        await context.SaveChangesAsync();
    }

    private async Task<SendChatMessageResult> SendAsync(string text)
    {
        await using var context = database.CreateContext();
        return await new FriendChatService(context, clock, new PlayerPresenceTracker()).SendMessageAsync(ana, bia, text, default);
    }
}
