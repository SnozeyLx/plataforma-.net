using Plataforma.AuthApi.Services;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

/// <summary>Casual-coin changes reported by game servers are applied once per settlement id.</summary>
[TestClass]
public sealed class PokerWalletServiceTests
{
    private WalletFixture fixture = null!;
    private Guid player;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        fixture = new WalletFixture();
        player = await fixture.Database.AddUserAsync("jogador");
        var gameId = await fixture.Database.AddGameAsync(PokerWalletService.GameSlug, 0);
        await using var context = fixture.Database.CreateContext();
        context.GameEntitlements.Add(new GameEntitlement { UserId = player, GameId = gameId, GrantType = "Test", GrantedAtUtc = fixture.NowUtc });
        await context.SaveChangesAsync();
    }

    [TestCleanup]
    public void Cleanup() => fixture.Dispose();

    [TestMethod]
    public async Task RetriedDelta_WithTheSameSettlementId_IsAppliedOnce()
    {
        var settlement = Guid.NewGuid();

        var first = await ApplyAsync(300, settlement);
        var retry = await ApplyAsync(300, settlement);
        var next = await ApplyAsync(-100, Guid.NewGuid());

        Assert.AreEqual(PokerWalletService.StarterCoins + 300, first);
        Assert.AreEqual(PokerWalletService.StarterCoins + 300, retry);
        Assert.AreEqual(PokerWalletService.StarterCoins + 200, next);
    }

    [TestMethod]
    public async Task ParallelRetries_OfOneSettlement_ApplyOnce()
    {
        TestDatabase.RequireMySqlForConcurrency();
        await ApplyAsync(1, Guid.NewGuid()); // creates the wallet
        var settlement = Guid.NewGuid();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => ApplyAsync(500, settlement))));

        Assert.AreEqual(PokerWalletService.StarterCoins + 501, await ApplyAsync(0, null));
    }

    private async Task<long?> ApplyAsync(long delta, Guid? settlementId)
    {
        await using var context = fixture.Database.CreateContext();
        return await new PokerWalletService(context, fixture.Clock).ApplyDeltaAsync(player, delta, settlementId, default);
    }
}
