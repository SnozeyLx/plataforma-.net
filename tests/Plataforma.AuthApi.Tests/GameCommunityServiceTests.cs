using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class GameCommunityServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private TestDatabase database = null!;
    private ManualTimeProvider clock = null!;
    private Guid gameId;
    private Guid ana;
    private Guid bia;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        database = new TestDatabase();
        clock = new ManualTimeProvider(Start);
        gameId = await database.AddGameAsync("poker-party", 1990);
        ana = await database.AddUserAsync("ana");
        bia = await database.AddUserAsync("bia");
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    private async Task<T> WithServiceAsync<T>(Func<GameCommunityService, Task<T>> action)
    {
        await using var context = database.CreateContext();
        return await action(new GameCommunityService(context, clock));
    }

    private async Task GrantAsync(Guid userId, Guid game, string grantType = "WalletPurchase", DateTime? at = null)
    {
        await using var context = database.CreateContext();
        context.GameEntitlements.Add(new GameEntitlement
        {
            UserId = userId,
            GameId = game,
            GrantType = grantType,
            GrantedAtUtc = at ?? Start.UtcDateTime
        });
        await context.SaveChangesAsync();
    }

    // ---------- Reviews ----------

    [TestMethod]
    public async Task Review_RequiresOwningTheGame()
    {
        var result = await WithServiceAsync(s => s.UpsertReviewAsync(
            ana, "poker-party", new UpsertGameReviewRequest(true, "Muito divertido com os amigos!"), default));

        Assert.AreEqual(ServiceResultStatus.Forbidden, result.Status);
    }

    [TestMethod]
    public async Task Review_TooShort_IsRejected()
    {
        await GrantAsync(ana, gameId);

        var result = await WithServiceAsync(s => s.UpsertReviewAsync(
            ana, "poker-party", new UpsertGameReviewRequest(true, "  bom  "), default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
    }

    [TestMethod]
    public async Task Review_CreateThenEdit_KeepsOneReviewAndUpdatesSummary()
    {
        await GrantAsync(ana, gameId);
        await GrantAsync(bia, gameId);

        var created = await WithServiceAsync(s => s.UpsertReviewAsync(
            ana, "poker-party", new UpsertGameReviewRequest(true, "Muito divertido com os amigos!"), default));
        clock.Advance(TimeSpan.FromMinutes(5));
        var edited = await WithServiceAsync(s => s.UpsertReviewAsync(
            ana, "poker-party", new UpsertGameReviewRequest(false, "Mudei de ideia depois da atualização."), default));
        await WithServiceAsync(s => s.UpsertReviewAsync(
            bia, "poker-party", new UpsertGameReviewRequest(true, "Ótimo para jogar no navegador."), default));

        Assert.AreEqual(ServiceResultStatus.Created, created.Status);
        Assert.AreEqual(ServiceResultStatus.Ok, edited.Status);
        Assert.AreEqual(created.Value!.ReviewId, edited.Value!.ReviewId);

        var page = await WithServiceAsync(s => s.GetReviewsAsync(ana, "poker-party", null, null, 10, default));
        Assert.AreEqual(2, page.Value!.Summary.TotalReviews);
        Assert.AreEqual(1, page.Value.Summary.PositiveReviews);
        Assert.AreEqual(50, page.Value.Summary.PositivePercent);
        Assert.IsTrue(page.Value.CanReview);
        Assert.IsNotNull(page.Value.ViewerReview);
        Assert.IsFalse(page.Value.ViewerReview.IsRecommended);
        // The viewer's own review is returned apart, not repeated in the list.
        Assert.HasCount(1, page.Value.Items);
        Assert.AreEqual("bia", page.Value.Items[0].PlayerName);
    }

    [TestMethod]
    public async Task Reviews_FilterAndPaginate()
    {
        for (var i = 0; i < 3; i++)
        {
            var user = await database.AddUserAsync($"player{i}");
            await GrantAsync(user, gameId);
            clock.Advance(TimeSpan.FromMinutes(1));
            await WithServiceAsync(s => s.UpsertReviewAsync(
                user, "poker-party", new UpsertGameReviewRequest(i != 1, $"Avaliação número {i} do jogo."), default));
        }

        var negative = await WithServiceAsync(s => s.GetReviewsAsync(null, "poker-party", "negative", null, 10, default));
        Assert.HasCount(1, negative.Value!.Items);
        Assert.IsFalse(negative.Value.CanReview);

        var first = await WithServiceAsync(s => s.GetReviewsAsync(null, "poker-party", null, null, 2, default));
        Assert.HasCount(2, first.Value!.Items);
        Assert.AreEqual("player2", first.Value.Items[0].PlayerName);
        Assert.IsNotNull(first.Value.NextCursor);

        var second = await WithServiceAsync(s => s.GetReviewsAsync(null, "poker-party", null, first.Value.NextCursor, 2, default));
        Assert.HasCount(1, second.Value!.Items);
        Assert.IsNull(second.Value.NextCursor);
    }

    [TestMethod]
    public void Summary_UsesSteamLikeLabels()
    {
        Assert.AreEqual("Sem avaliações", GameCommunityService.BuildSummary(0, 0).Label);
        Assert.AreEqual("Positivas", GameCommunityService.BuildSummary(5, 5).Label);
        Assert.AreEqual("Extremamente positivas", GameCommunityService.BuildSummary(100, 97).Label);
        Assert.AreEqual("Muito positivas", GameCommunityService.BuildSummary(60, 50).Label);
        Assert.AreEqual("Neutras", GameCommunityService.BuildSummary(10, 5).Label);
        Assert.AreEqual("Negativas", GameCommunityService.BuildSummary(10, 1).Label);
    }

    // ---------- Comments ----------

    [TestMethod]
    public async Task Comment_CooldownBlocksFlooding()
    {
        var first = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Alguém pra jogar hoje?"), default));
        var flood = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Alguém?"), default));
        clock.Advance(GameCommunityService.CommentCooldown);
        var later = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Bora às 20h"), default));

        Assert.AreEqual(ServiceResultStatus.Created, first.Status);
        Assert.AreEqual(ServiceResultStatus.Conflict, flood.Status);
        Assert.AreEqual(ServiceResultStatus.Created, later.Status);

        var page = await WithServiceAsync(s => s.GetCommentsAsync(null, false, "poker-party", null, 20, default));
        Assert.AreEqual(2, page.Value!.TotalComments);
        Assert.AreEqual("Bora às 20h", page.Value.Items[0].Body);
        Assert.IsFalse(page.Value.Items[0].CanDelete);
    }

    [TestMethod]
    public async Task Comment_SentTwiceInARow_IsStoredOnce()
    {
        var first = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Alguém pra jogar hoje?"), default));
        var repeat = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Alguém pra jogar hoje?"), default));

        Assert.AreEqual(ServiceResultStatus.Created, repeat.Status);
        Assert.AreEqual(first.Value!.CommentId, repeat.Value!.CommentId);
        var page = await WithServiceAsync(s => s.GetCommentsAsync(null, false, "poker-party", null, 20, default));
        Assert.AreEqual(1, page.Value!.TotalComments);
    }

    [TestMethod]
    public async Task Comment_ParallelDoubleClick_IsStoredOnce()
    {
        TestDatabase.RequireMySqlForConcurrency();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Bora às 20h"), default)))));

        Assert.IsTrue(results.All(result => result.Status == ServiceResultStatus.Created));
        Assert.AreEqual(1, results.Select(result => result.Value!.CommentId).Distinct().Count());
        var page = await WithServiceAsync(s => s.GetCommentsAsync(null, false, "poker-party", null, 20, default));
        Assert.AreEqual(1, page.Value!.TotalComments);
    }

    [TestMethod]
    public async Task Comment_ParallelDifferentTexts_RespectTheCooldown()
    {
        TestDatabase.RequireMySqlForConcurrency();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest($"Mensagem {i}"), default)))));

        Assert.AreEqual(1, results.Count(result => result.Status == ServiceResultStatus.Created));
        var page = await WithServiceAsync(s => s.GetCommentsAsync(null, false, "poker-party", null, 20, default));
        Assert.AreEqual(1, page.Value!.TotalComments);
    }

    [TestMethod]
    public async Task ReviewVote_ParallelClicks_AllSucceed()
    {
        TestDatabase.RequireMySqlForConcurrency();
        await GrantAsync(ana, gameId);
        var review = await WithServiceAsync(s => s.UpsertReviewAsync(
            ana, "poker-party", new UpsertGameReviewRequest(true, "Muito divertido com os amigos!"), default));

        var votes = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() =>
            WithServiceAsync(s => s.VoteReviewAsync(
                bia, "poker-party", review.Value!.ReviewId, new VoteGameReviewRequest(i % 2 == 0 ? true : null, false), default)))));

        Assert.IsTrue(votes.All(vote => vote.Status == ServiceResultStatus.Ok));
    }

    [TestMethod]
    public async Task Comment_EmptyBody_IsRejected()
    {
        var result = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("   \n  "), default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
    }

    [TestMethod]
    public async Task Comment_OnlyAuthorOrAdminCanDelete()
    {
        var comment = await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Comentário da Ana"), default));
        var id = comment.Value!.CommentId;

        var byOther = await WithServiceAsync(s => s.DeleteCommentAsync(bia, false, "poker-party", id, default));
        var byAdmin = await WithServiceAsync(s => s.DeleteCommentAsync(bia, true, "poker-party", id, default));

        Assert.AreEqual(ServiceResultStatus.Forbidden, byOther.Status);
        Assert.AreEqual(ServiceResultStatus.Ok, byAdmin.Status);
    }

    [TestMethod]
    public async Task Comments_FromBlockedPlayersAreHidden()
    {
        await WithServiceAsync(s => s.CreateCommentAsync(ana, "poker-party", new CreateGameCommentRequest("Oi pessoal"), default));
        await using (var context = database.CreateContext())
        {
            context.UserBlocks.Add(new UserBlock { BlockerUserId = bia, BlockedUserId = ana, CreatedAtUtc = Start.UtcDateTime });
            await context.SaveChangesAsync();
        }

        var forBia = await WithServiceAsync(s => s.GetCommentsAsync(bia, false, "poker-party", null, 20, default));
        var forAnonymous = await WithServiceAsync(s => s.GetCommentsAsync(null, false, "poker-party", null, 20, default));

        Assert.IsEmpty(forBia.Value!.Items);
        Assert.HasCount(1, forAnonymous.Value!.Items);
    }

    // ---------- Best sellers ----------

    [TestMethod]
    public async Task TopSellers_CountOnlyRecentPaidPurchases()
    {
        var dash = await database.AddGameAsync("dash-and-crash", 0);
        var other = await database.AddGameAsync("other-game", 990);
        await GrantAsync(ana, gameId);
        await GrantAsync(bia, gameId);
        await GrantAsync(ana, other);
        await GrantAsync(bia, dash, grantType: "StoreFree");
        var carla = await database.AddUserAsync("carla");
        await GrantAsync(carla, other, at: Start.UtcDateTime.AddDays(-60));

        await using var context = database.CreateContext();
        var service = new StoreCatalogService(context, OptionsFactory.Create(new GameDeliveryOptions()), clock);
        var top = await service.GetTopSellersAsync(null, 30, 8, default);

        CollectionAssert.AreEqual(new[] { "poker-party", "other-game" }, top.Select(g => g.Slug).ToArray());
    }
}
