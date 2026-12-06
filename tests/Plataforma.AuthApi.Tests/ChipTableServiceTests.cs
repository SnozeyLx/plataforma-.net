using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class ChipTableServiceTests
{
    private const string Table = "lobby-1";
    private static readonly int[] Faces = [1, 5, 10, 25, 50];

    private WalletFixture fixture = null!;
    private Guid gameId;
    private Guid alice;
    private Guid bruno;
    private readonly Dictionary<int, Guid> chipItems = [];

    [TestInitialize]
    public async Task InitializeAsync()
    {
        fixture = new WalletFixture();
        alice = await fixture.Database.AddUserAsync("alice");
        bruno = await fixture.Database.AddUserAsync("bruno");
        gameId = await fixture.Database.AddGameAsync("poker-party", 0);

        await using var context = fixture.Database.CreateContext();
        foreach (var face in Faces)
        {
            var item = new GameItem
            {
                GameId = gameId,
                Slug = $"poker-party-ficha-{face}",
                Name = $"Ficha {face}",
                Kind = GameItemKind.Chip,
                FaceValue = face,
                ReferencePriceCents = face * 10,
                CreatedAtUtc = fixture.NowUtc,
                UpdatedAtUtc = fixture.NowUtc
            };
            context.GameItems.Add(item);
            chipItems[face] = item.Id;
        }

        await context.SaveChangesAsync();
    }

    [TestCleanup]
    public void Cleanup() => fixture.Dispose();

    [TestMethod]
    public async Task BuyIn_LocksChosenChipsAsInPlay()
    {
        await GiveAsync(alice, (10, 3), (5, 2));

        var result = await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (10, 2), (5, 1)), default));
        var wallet = await WithChipsAsync(chips => chips.GetChipsAsync(alice, "poker-party", default));

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.AreEqual(25, result.Value!.BuyInUnits);
        Assert.AreEqual(25, wallet!.InPlayUnits);
        Assert.AreEqual(15, wallet.FreeUnits);
        Assert.IsNotNull(wallet.OpenSession);
    }

    [TestMethod]
    public async Task BuyIn_WithoutEnoughFreeChips_LocksNothing()
    {
        await GiveAsync(alice, (10, 1), (5, 1));

        var result = await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (10, 1), (5, 2)), default));
        var wallet = await WithChipsAsync(chips => chips.GetChipsAsync(alice, "poker-party", default));

        Assert.AreEqual(ServiceResultStatus.Conflict, result.Status);
        Assert.AreEqual(0, wallet!.InPlayUnits);
        Assert.IsNull(wallet.OpenSession);
    }

    [TestMethod]
    public async Task BuyIn_AtSecondTable_IsRejected()
    {
        await GiveAsync(alice, (10, 4));
        await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (10, 2)), default));

        var second = await WithChipsAsync(chips => chips.BuyInAsync("lobby-2", BuyIn(alice, (10, 2)), default));

        Assert.AreEqual(ServiceResultStatus.Conflict, second.Status);
    }

    [TestMethod]
    public async Task InPlayChip_CannotBeListed()
    {
        await GiveAsync(alice, (10, 1));
        await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (10, 1)), default));
        var copyId = await CopyIdsAsync(alice).ContinueWith(task => task.Result.Single());

        var listing = await fixture.WithMarketAsync(market => market.CreateListingAsync(alice, copyId, 100, default));

        Assert.AreEqual(ServiceResultStatus.Conflict, listing.Status);
    }

    [TestMethod]
    public async Task SettleHand_ThatChangesTheTableTotal_IsRejected()
    {
        var (a, b) = await SeatBothAsync();

        var result = await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 60), (b, 50)), default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
    }

    [TestMethod]
    public async Task SettleHand_IsIdempotent()
    {
        var (a, b) = await SeatBothAsync();

        var first = await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 70), (b, 30)), default));
        var retry = await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 70), (b, 30)), default));

        Assert.AreEqual(20, first.Value!.MovedUnits);
        Assert.IsTrue(retry.Value!.AlreadySettled);
        Assert.AreEqual(70, (await SessionAsync(a)).StackUnits);
    }

    [TestMethod]
    public async Task CashOut_MovesLostChipsToWinnerThroughTheBank_AndConservesFaceValue()
    {
        var (a, b) = await SeatBothAsync(); // alice 50 (one 50), bruno 50 (five 10s)
        await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 22), (b, 78)), default));

        var aliceOut = await WithChipsAsync(chips => chips.CashOutAsync(a, "Left", default));
        var brunoOut = await WithChipsAsync(chips => chips.CashOutAsync(b, "Left", default));

        Assert.AreEqual(ServiceResultStatus.Ok, aliceOut.Status);
        Assert.AreEqual(-28, aliceOut.Value!.NetUnits);
        Assert.AreEqual(22, await FaceValueAsync(alice));
        Assert.AreEqual(78, await FaceValueAsync(bruno));
        Assert.AreEqual(78, brunoOut.Value!.FinalUnits);

        // Bruno keeps his own five 10s and gets 28 more.
        await using var context = fixture.Database.CreateContext();
        var brunoTens = await context.UserInventoryItems.CountAsync(copy => copy.UserId == bruno && copy.ItemId == chipItems[10] && copy.AcquisitionType == "Grant");
        Assert.AreEqual(5, brunoTens);
        Assert.IsFalse(await context.UserInventoryItems.AnyAsync(copy => copy.Status == InventoryItemStatus.InPlay));
        Assert.IsFalse(await context.ChipTableSessions.AnyAsync(session => session.Status == ChipTableSessionStatus.Open));
    }

    [TestMethod]
    public async Task CashOut_Twice_IsAConflict()
    {
        var (a, _) = await SeatBothAsync();
        await WithChipsAsync(chips => chips.CashOutAsync(a, "Left", default));

        var again = await WithChipsAsync(chips => chips.CashOutAsync(a, "Left", default));

        Assert.AreEqual(ServiceResultStatus.Conflict, again.Status);
        Assert.AreEqual(50, await FaceValueAsync(alice));
    }

    [TestMethod]
    public async Task CashOut_PaysWinnerWithChipsAlreadyInTheBankBeforeMinting()
    {
        var (a, b) = await SeatBothAsync();
        await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 0), (b, 100)), default));
        await WithChipsAsync(chips => chips.CashOutAsync(a, "Left", default)); // alice's 50 goes to the bank

        await WithChipsAsync(chips => chips.CashOutAsync(b, "Left", default));

        await using var context = fixture.Database.CreateContext();
        var fifty = await context.UserInventoryItems.SingleAsync(copy => copy.ItemId == chipItems[50]);
        Assert.AreEqual(bruno, fifty.UserId);
        Assert.AreEqual(6, await context.UserInventoryItems.CountAsync()); // one 50 + five 10s: nothing minted
    }

    [TestMethod]
    public async Task Sweep_PaysTheLastSettledStackOfSilentSessions()
    {
        var (a, b) = await SeatBothAsync();
        await WithChipsAsync(chips => chips.SettleHandAsync(Table, Hand("h1", (a, 40), (b, 60)), default));
        fixture.Clock.Advance(TimeSpan.FromMinutes(11));

        var swept = await WithChipsAsync(chips => chips.SweepStaleSessionsAsync(TimeSpan.FromMinutes(10), default));

        Assert.AreEqual(2, swept);
        Assert.AreEqual(40, await FaceValueAsync(alice));
        Assert.AreEqual(60, await FaceValueAsync(bruno));
    }

    [TestMethod]
    public async Task StorePurchase_OfChipsInQuantity_DebitsOnceAndAddsAllCopies()
    {
        await fixture.Database.FundAsync(alice, 1000, fixture.NowUtc);

        var result = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(alice, "poker-party-ficha-5", 20, default));

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.AreEqual(0, result.Value!.BalanceCents);
        Assert.AreEqual(20, result.Value.Quantity);
        Assert.AreEqual(100, await FaceValueAsync(alice));
    }

    [TestMethod]
    public async Task BulkListing_AndBuyCheapest_MoveSeveralChips()
    {
        await GiveAsync(alice, (1, 30));
        await fixture.Database.FundAsync(bruno, 1000, fixture.NowUtc);

        var listed = await fixture.WithMarketAsync(market => market.CreateBulkListingAsync(alice, "poker-party-ficha-1", 25, 12, default));
        var bought = await fixture.WithMarketAsync(market => market.BuyCheapestAsync(bruno, "poker-party-ficha-1", 10, 12, default));

        Assert.HasCount(25, listed.Value!);
        Assert.AreEqual(10, bought.Value!.Bought);
        Assert.AreEqual(120, bought.Value.SpentCents);
        Assert.AreEqual(10, await FaceValueAsync(bruno));
    }

    [TestMethod]
    public async Task BuyIn_RetriedWithTheSameRequestId_ReturnsTheSameSessionWithoutLockingMore()
    {
        await GiveAsync(alice, (10, 4));
        var requestId = Guid.NewGuid();
        var request = BuyIn(alice, (10, 2)) with { RequestId = requestId };

        var first = await WithChipsAsync(chips => chips.BuyInAsync(Table, request, default));
        var retry = await WithChipsAsync(chips => chips.BuyInAsync(Table, request, default));
        var wallet = await WithChipsAsync(chips => chips.GetChipsAsync(alice, "poker-party", default));

        Assert.AreEqual(ServiceResultStatus.Created, first.Status);
        Assert.AreEqual(ServiceResultStatus.Ok, retry.Status);
        Assert.AreEqual(first.Value!.SessionId, retry.Value!.SessionId);
        Assert.AreEqual(20, wallet!.InPlayUnits);
    }

    [TestMethod]
    public async Task CashOut_FreesThePlayerForAnotherTable()
    {
        await GiveAsync(alice, (10, 4));
        var first = await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (10, 2)), default));
        await WithChipsAsync(chips => chips.CashOutAsync(first.Value!.SessionId, "Left", default));

        var second = await WithChipsAsync(chips => chips.BuyInAsync("lobby-2", BuyIn(alice, (10, 2)), default));

        Assert.AreEqual(ServiceResultStatus.Created, second.Status);
    }

    [TestMethod]
    public async Task ParallelBuyIns_OpenOnlyOneTable()
    {
        TestDatabase.RequireMySqlForConcurrency();
        await GiveAsync(alice, (10, 10));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(index =>
            Task.Run(() => WithChipsAsync(chips => chips.BuyInAsync($"lobby-{index}", BuyIn(alice, (10, 2)), default)))));

        Assert.AreEqual(1, results.Count(result => result.Status == ServiceResultStatus.Created));
        await using var context = fixture.Database.CreateContext();
        Assert.AreEqual(1, await context.ChipTableSessions.CountAsync(session => session.UserId == alice && session.Status == ChipTableSessionStatus.Open));
        Assert.AreEqual(2, await context.UserInventoryItems.CountAsync(copy => copy.UserId == alice && copy.Status == InventoryItemStatus.InPlay));
    }

    [TestMethod]
    public async Task HandAndCashOutAtTheSameTime_NeverCreateOrDestroyChips()
    {
        TestDatabase.RequireMySqlForConcurrency();
        for (var round = 0; round < 8; round++)
        {
            var loser = await fixture.Database.AddUserAsync($"perde{round}");
            var winner = await fixture.Database.AddUserAsync($"ganha{round}");
            var table = $"mesa-{round}";
            await GiveAsync(loser, (50, 1));
            await GiveAsync(winner, (10, 5));
            var l = (await WithChipsAsync(chips => chips.BuyInAsync(table, BuyIn(loser, (50, 1)), default))).Value!.SessionId;
            var w = (await WithChipsAsync(chips => chips.BuyInAsync(table, BuyIn(winner, (10, 5)), default))).Value!.SessionId;

            // The loser leaves while the hand that takes all their chips is being reported.
            await Task.WhenAll(
                Task.Run(() => WithChipsAsync(chips => chips.SettleHandAsync(table, Hand($"h{round}", (l, 0), (w, 100)), default))),
                Task.Run(() => WithChipsAsync(chips => chips.CashOutAsync(l, "Left", default))));
            await WithChipsAsync(chips => chips.CashOutAsync(w, "Left", default));

            Assert.AreEqual(100, await FaceValueAsync(loser) + await FaceValueAsync(winner), $"Rodada {round}: o valor das fichas mudou.");
        }
    }

    [TestMethod]
    public async Task ParallelCashOuts_NeverShareTheSameBankChip()
    {
        TestDatabase.RequireMySqlForConcurrency();
        for (var round = 0; round < 6; round++)
        {
            // Two tables; at each, a loser leaves first so the bank holds a 50 for each winner.
            var winners = new List<(Guid User, Guid Session)>();
            for (var table = 0; table < 2; table++)
            {
                var loser = await fixture.Database.AddUserAsync($"p{round}x{table}");
                var winner = await fixture.Database.AddUserAsync($"g{round}x{table}");
                var key = $"m{round}x{table}";
                await GiveAsync(loser, (50, 1));
                await GiveAsync(winner, (10, 5));
                var l = (await WithChipsAsync(chips => chips.BuyInAsync(key, BuyIn(loser, (50, 1)), default))).Value!.SessionId;
                var w = (await WithChipsAsync(chips => chips.BuyInAsync(key, BuyIn(winner, (10, 5)), default))).Value!.SessionId;
                await WithChipsAsync(chips => chips.SettleHandAsync(key, Hand("h", (l, 0), (w, 100)), default));
                await WithChipsAsync(chips => chips.CashOutAsync(l, "Left", default));
                winners.Add((winner, w));
            }

            await Task.WhenAll(winners.Select(entry => Task.Run(() => WithChipsAsync(chips => chips.CashOutAsync(entry.Session, "Left", default)))));

            foreach (var (user, _) in winners)
            {
                Assert.AreEqual(100, await FaceValueAsync(user), $"Rodada {round}: um vencedor recebeu menos do que ganhou.");
            }
        }
    }

    private async Task<(Guid Alice, Guid Bruno)> SeatBothAsync()
    {
        await GiveAsync(alice, (50, 1));
        await GiveAsync(bruno, (10, 5));
        var a = await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(alice, (50, 1)), default));
        var b = await WithChipsAsync(chips => chips.BuyInAsync(Table, BuyIn(bruno, (10, 5)), default));
        return (a.Value!.SessionId, b.Value!.SessionId);
    }

    private async Task GiveAsync(Guid userId, params (int Face, int Count)[] chips)
    {
        await using var context = fixture.Database.CreateContext();
        foreach (var (face, count) in chips)
        {
            for (var index = 0; index < count; index++)
            {
                context.UserInventoryItems.Add(new UserInventoryItem
                {
                    UserId = userId,
                    ItemId = chipItems[face],
                    AcquisitionType = "Grant",
                    AcquiredAtUtc = fixture.NowUtc
                });
            }
        }

        await context.SaveChangesAsync();
    }

    private async Task<long> FaceValueAsync(Guid userId)
    {
        await using var context = fixture.Database.CreateContext();
        var items = await context.UserInventoryItems.Where(copy => copy.UserId == userId).Select(copy => copy.ItemId).ToListAsync();
        return items.Sum(itemId => (long)chipItems.Single(entry => entry.Value == itemId).Key);
    }

    private async Task<List<Guid>> CopyIdsAsync(Guid userId)
    {
        await using var context = fixture.Database.CreateContext();
        return await context.UserInventoryItems.Where(copy => copy.UserId == userId).Select(copy => copy.Id).ToListAsync();
    }

    private async Task<ChipTableSession> SessionAsync(Guid sessionId)
    {
        await using var context = fixture.Database.CreateContext();
        return await context.ChipTableSessions.SingleAsync(session => session.Id == sessionId);
    }

    private static ChipBuyInRequest BuyIn(Guid userId, params (int Face, int Count)[] chips) =>
        new(userId, "poker-party", chips.Select(chip => new ChipCountRequest(chip.Face, chip.Count)).ToArray());

    private static ChipHandSettlementRequest Hand(string key, params (Guid Session, long Stack)[] stacks) =>
        new(key, stacks.Select(stack => new ChipStackReport(stack.Session, stack.Stack)).ToArray());

    private async Task<T> WithChipsAsync<T>(Func<ChipTableService, Task<T>> action)
    {
        await using var context = fixture.Database.CreateContext();
        return await action(new ChipTableService(context, fixture.Clock, NullLogger<ChipTableService>.Instance));
    }
}
