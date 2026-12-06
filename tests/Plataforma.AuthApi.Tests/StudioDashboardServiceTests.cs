using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class StudioDashboardServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private TestDatabase database = null!;
    private ManualTimeProvider clock = null!;
    private Guid studioId;
    private Guid gameId;
    private Guid owner;
    private Guid outsider;
    private Guid fan;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        database = new TestDatabase();
        clock = new ManualTimeProvider(Start);
        owner = await database.AddUserAsync("dono");
        outsider = await database.AddUserAsync("estranho");
        fan = await database.AddUserAsync("fa");
        gameId = await database.AddGameAsync("poker-party", 2990);

        await using var context = database.CreateContext();
        var studio = new Studio { Name = "Vertex Lab", Slug = "vertex-lab", CreatedAtUtc = Start.UtcDateTime, UpdatedAtUtc = Start.UtcDateTime };
        context.Studios.Add(studio);
        studioId = studio.Id;
        var game = await context.Games.SingleAsync(g => g.Id == gameId);
        game.StudioId = studio.Id;
        context.StudioMembers.Add(new StudioMember { StudioId = studio.Id, UserId = owner, Role = StudioMember.OwnerRole, AddedAtUtc = Start.UtcDateTime });
        context.WishlistItems.Add(new WishlistItem { UserId = fan, GameId = gameId, NotifyOnDiscount = true, AddedAtUtc = Start.UtcDateTime });
        await context.SaveChangesAsync();
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    private async Task<T> WithServiceAsync<T>(Func<StudioDashboardService, Task<T>> action)
    {
        await using var context = database.CreateContext();
        return await action(new StudioDashboardService(context, clock));
    }

    [TestMethod]
    public async Task Dashboard_ListsOnlyTheMembersStudios()
    {
        var mine = await WithServiceAsync(s => s.GetDashboardAsync(owner, false, default));
        var none = await WithServiceAsync(s => s.GetDashboardAsync(outsider, false, default));
        var admin = await WithServiceAsync(s => s.GetDashboardAsync(outsider, true, default));

        Assert.HasCount(1, mine.Studios);
        Assert.AreEqual("poker-party", mine.Studios[0].Games.Single().Slug);
        Assert.IsTrue(mine.Studios[0].CanManageMembers);
        Assert.AreEqual(1, mine.Studios[0].Games[0].Stats.Wishlists);
        Assert.IsEmpty(none.Studios);
        Assert.HasCount(1, admin.Studios);
    }

    [TestMethod]
    public async Task Pricing_OutsiderIsForbidden()
    {
        var result = await WithServiceAsync(s => s.UpdatePricingAsync(
            outsider, false, "poker-party", new UpdateGamePricingRequest(1990, 0, null, null), default));

        Assert.AreEqual(ServiceResultStatus.Forbidden, result.Status);
    }

    [TestMethod]
    public async Task Pricing_ImmediatePromotion_AppliesNotifiesWishlistAndIsAudited()
    {
        var result = await WithServiceAsync(s => s.UpdatePricingAsync(
            owner, false, "poker-party",
            new UpdateGamePricingRequest(2990, 50, null, Start.AddDays(7)), default));

        Assert.AreEqual(ServiceResultStatus.Ok, result.Status);
        Assert.AreEqual(50, result.Value!.ActiveDiscountPercent);
        Assert.AreEqual(1495, result.Value.EffectivePriceCents);

        await using var context = database.CreateContext();
        var notification = await context.UserNotifications.SingleAsync(n => n.UserId == fan);
        Assert.AreEqual(NotificationType.WishlistDiscount, notification.Type);
        Assert.AreEqual(1, await context.GamePriceChanges.CountAsync(c => c.GameId == gameId && c.ChangedByUserId == owner));

        // The store charges the promotional price while it is live, and the full price after it ends.
        var store = new StoreCatalogService(context, OptionsFactory.Create(new GameDeliveryOptions()), clock);
        Assert.AreEqual(50, (await store.GetGameDetailAsync(null, "poker-party", default))!.DiscountPercent);
        clock.Advance(TimeSpan.FromDays(8));
        Assert.AreEqual(0, (await store.GetGameDetailAsync(null, "poker-party", default))!.DiscountPercent);
    }

    [TestMethod]
    public async Task Pricing_ScheduledPromotion_StartsLaterWithoutNotifyingYet()
    {
        var result = await WithServiceAsync(s => s.UpdatePricingAsync(
            owner, false, "poker-party",
            new UpdateGamePricingRequest(2990, 30, Start.AddDays(2), Start.AddDays(5)), default));

        Assert.AreEqual(0, result.Value!.ActiveDiscountPercent);
        Assert.AreEqual(2990, result.Value.EffectivePriceCents);
        await using var context = database.CreateContext();
        Assert.AreEqual(0, await context.UserNotifications.CountAsync());
    }

    [TestMethod]
    public void Pricing_RejectsInvalidValues()
    {
        var now = Start.UtcDateTime;
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(-1, 0, null, null), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(StudioDashboardService.MaxPriceCents + 1, 0, null, null), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(2990, 99, null, null), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(0, 20, null, null), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(2990, 20, null, Start.AddHours(-1)), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(2990, 20, Start.AddDays(3), Start.AddDays(2)), now));
        Assert.IsNotNull(StudioDashboardService.ValidatePricing(new(2990, 20, null, Start.AddDays(200)), now));
        Assert.IsNull(StudioDashboardService.ValidatePricing(new(2990, 20, null, Start.AddDays(10)), now));
        Assert.IsNull(StudioDashboardService.ValidatePricing(new(1990, 0, null, null), now));
    }

    [TestMethod]
    public async Task Update_PrependsChangelogAndNotifiesOwners()
    {
        await using (var context = database.CreateContext())
        {
            context.GameEntitlements.Add(new GameEntitlement { UserId = fan, GameId = gameId, GrantType = "WalletPurchase", GrantedAtUtc = Start.UtcDateTime });
            await context.SaveChangesAsync();
        }

        var first = await WithServiceAsync(s => s.PublishUpdateAsync(
            owner, false, "poker-party", new PublishGameUpdateRequest("v1.1", ["Novo modo ranqueado", "Correções"]), default));
        var duplicate = await WithServiceAsync(s => s.PublishUpdateAsync(
            owner, false, "poker-party", new PublishGameUpdateRequest("V1.1", ["Outra"]), default));
        var invalid = await WithServiceAsync(s => s.PublishUpdateAsync(
            owner, false, "poker-party", new PublishGameUpdateRequest("versão nova!", ["x"]), default));

        Assert.AreEqual(ServiceResultStatus.Ok, first.Status);
        Assert.AreEqual(1, first.Value!.NotifiedPlayers);
        StringAssert.StartsWith(first.Value.ChangelogJson, "[{\"version\":\"v1.1\"");
        Assert.AreEqual(ServiceResultStatus.Conflict, duplicate.Status);
        Assert.AreEqual(ServiceResultStatus.ValidationFailed, invalid.Status);

        await using var check = database.CreateContext();
        Assert.AreEqual("v1.1", (await check.Games.SingleAsync(g => g.Id == gameId)).LatestVersion);
    }

    [TestMethod]
    public async Task Members_OwnerAddsEditorButEditorCannotManageTeam()
    {
        var added = await WithServiceAsync(s => s.AddMemberAsync(
            owner, false, "vertex-lab", new AddStudioMemberRequest("estranho", "Editor"), default));
        Assert.AreEqual(ServiceResultStatus.Ok, added.Status);

        var editorView = await WithServiceAsync(s => s.GetDashboardAsync(outsider, false, default));
        Assert.IsFalse(editorView.Studios.Single().CanManageMembers);
        Assert.IsEmpty(editorView.Studios.Single().Members);

        var editorTries = await WithServiceAsync(s => s.AddMemberAsync(
            outsider, false, "vertex-lab", new AddStudioMemberRequest("fa", "Owner"), default));
        Assert.AreEqual(ServiceResultStatus.Forbidden, editorTries.Status);

        var lastOwner = await WithServiceAsync(s => s.RemoveMemberAsync(owner, false, "vertex-lab", owner, default));
        Assert.AreEqual(ServiceResultStatus.Conflict, lastOwner.Status);
    }

    [TestMethod]
    public async Task StorePage_MembersSaveTrimmedContent_OutsidersAreBlocked()
    {
        var request = new StorePageContent(
            Badge: "  Escolha da produtora ",
            Headline: "Blefe, aposte e comemore.",
            Modes: [new StorePageModeContent("🃏", "Poker com amigos", "Mesas privadas."), new StorePageModeContent(null, "  ", null)],
            Highlights: ["Linha 1", "   "],
            Tags: ["Cartas", "cartas", "Social"]);

        var saved = await WithServiceAsync(s => s.UpdateStorePageAsync(owner, false, "poker-party", request, default));
        Assert.AreEqual(ServiceResultStatus.Ok, saved.Status);
        Assert.AreEqual("Escolha da produtora", saved.Value!.Badge);
        Assert.HasCount(1, saved.Value.Modes!);
        Assert.HasCount(1, saved.Value.Highlights!);
        CollectionAssert.AreEqual(new[] { "Cartas", "Social" }, saved.Value.Tags!.ToArray());

        var loaded = await WithServiceAsync(s => s.GetStorePageAsync(owner, false, "poker-party", default));
        Assert.AreEqual("Blefe, aposte e comemore.", loaded.Value!.Headline);

        var blocked = await WithServiceAsync(s => s.UpdateStorePageAsync(outsider, false, "poker-party", request, default));
        Assert.AreEqual(ServiceResultStatus.Forbidden, blocked.Status);

        var badUrl = await WithServiceAsync(s => s.UpdateStorePageAsync(
            owner, false, "poker-party", new StorePageContent(MediaUrl: "http://inseguro.example/x.gif"), default));
        Assert.AreEqual(ServiceResultStatus.ValidationFailed, badUrl.Status);
    }
}
