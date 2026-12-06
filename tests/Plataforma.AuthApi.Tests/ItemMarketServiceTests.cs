using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class ItemMarketServiceTests
{
    private WalletFixture fixture = null!;
    private Guid seller;
    private Guid buyer;
    private Guid itemId;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        fixture = new WalletFixture();
        seller = await fixture.Database.AddUserAsync("vendedor");
        buyer = await fixture.Database.AddUserAsync("comprador");
        var gameId = await fixture.Database.AddGameAsync("dash-and-crash", 0);
        itemId = await fixture.Database.AddItemAsync(gameId, "turbo", 2000, fixture.NowUtc.AddDays(-30));
    }

    [TestCleanup]
    public void Cleanup() => fixture.Dispose();

    [TestMethod]
    public async Task WalletSummary_SumsInventoryValueAndCopies()
    {
        await fixture.Database.FundAsync(seller, 10_000, fixture.NowUtc);
        var empty = await fixture.WithWalletAsync(wallet => wallet.GetSummaryAsync(seller, default));
        await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, default));
        await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, default));

        var summary = await fixture.WithWalletAsync(wallet => wallet.GetSummaryAsync(seller, default));

        Assert.AreEqual(0, empty.InventoryValueCents);
        Assert.AreEqual(0, empty.InventoryItemCount);
        Assert.AreEqual(0, empty.PendingWithdrawalCents);
        Assert.AreEqual(4000, summary.InventoryValueCents);
        Assert.AreEqual(2, summary.InventoryItemCount);
        Assert.AreEqual(6000, summary.BalanceCents);
    }

    [TestMethod]
    public async Task StorePurchase_RepeatedWithTheSameKey_ChargesOnce()
    {
        await fixture.Database.FundAsync(seller, 10_000, fixture.NowUtc);

        var first = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, "compra-1", default));
        var repeat = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, "compra-1", default));
        var another = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, "compra-2", default));

        Assert.AreEqual(ServiceResultStatus.Created, first.Status);
        Assert.AreEqual(ServiceResultStatus.Ok, repeat.Status);
        Assert.AreEqual(first.Value!.Item.InventoryItemId, repeat.Value!.Item.InventoryItemId);
        Assert.AreEqual(ServiceResultStatus.Created, another.Status);
        Assert.AreEqual(6000, await fixture.Database.BalanceAsync(seller));
    }

    [TestMethod]
    public async Task StorePurchase_ParallelWithTheSameKey_ChargesOnce()
    {
        TestDatabase.RequireMySqlForConcurrency();
        await fixture.Database.FundAsync(seller, 10_000, fixture.NowUtc);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            Task.Run(() => fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", 1, "mesma-compra", default)))));

        Assert.IsTrue(results.All(result => result.Value is not null), string.Join(", ", results.Select(result => result.Status)));
        Assert.AreEqual(1, results.Select(result => result.Value!.Item.InventoryItemId).Distinct().Count());
        Assert.AreEqual(8000, await fixture.Database.BalanceAsync(seller));
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));
        Assert.AreEqual(1, inventory.ItemCount);
    }

    [TestMethod]
    public async Task StorePurchase_DebitsReferenceValueAndAddsToInventory()
    {
        await fixture.Database.FundAsync(seller, 5000, fixture.NowUtc);

        var result = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", default));
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.AreEqual(3000, result.Value!.BalanceCents);
        Assert.AreEqual(2000, inventory.TotalValueCents);
        Assert.AreEqual(1, inventory.ItemCount);
    }

    [TestMethod]
    public async Task StorePurchase_WithoutBalance_AddsNothing()
    {
        await fixture.Database.FundAsync(seller, 1000, fixture.NowUtc);

        var result = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", default));

        Assert.AreEqual(ServiceResultStatus.InsufficientFunds, result.Status);
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));
        Assert.AreEqual(0, inventory.ItemCount);
    }

    [TestMethod]
    public async Task Listing_OutsidePriceBounds_IsRejected()
    {
        var copy = await GiveItemToSellerAsync();

        var tooCheap = await ListAsync(copy, 999); // min 50% of 2000
        var tooExpensive = await ListAsync(copy, 6001); // max 300% of 2000

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, tooCheap.Status);
        Assert.AreEqual(ServiceResultStatus.ValidationFailed, tooExpensive.Status);
    }

    [TestMethod]
    public async Task Listing_SameCopyTwice_IsAConflict()
    {
        var copy = await GiveItemToSellerAsync();
        await ListAsync(copy, 2500);

        var second = await ListAsync(copy, 2600);

        Assert.AreEqual(ServiceResultStatus.Conflict, second.Status);
    }

    [TestMethod]
    public async Task Listing_OfSomeoneElsesCopy_IsNotFound()
    {
        var copy = await GiveItemToSellerAsync();

        var result = await fixture.WithMarketAsync(market => market.CreateListingAsync(buyer, copy, 2500, default));

        Assert.AreEqual(ServiceResultStatus.NotFound, result.Status);
    }

    [TestMethod]
    public async Task Sale_MovesItemAndMoneyWithFifteenPercentFee()
    {
        var copy = await GiveItemToSellerAsync();
        var listing = (await ListAsync(copy, 2500)).Value!;
        await fixture.Database.FundAsync(buyer, 3000, fixture.NowUtc);
        var sellerBefore = await fixture.Database.BalanceAsync(seller);

        var result = await fixture.WithMarketAsync(market => market.BuyListingAsync(buyer, listing.ListingId, default));

        Assert.AreEqual(ServiceResultStatus.Ok, result.Status);
        var fee = StorePricing.GetMarketFeeCents(2500, 15); // 375
        Assert.AreEqual(375, fee);
        Assert.AreEqual(500, await fixture.Database.BalanceAsync(buyer));
        Assert.AreEqual(sellerBefore + 2500 - fee, await fixture.Database.BalanceAsync(seller));

        var buyerInventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(buyer, default));
        var sellerInventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));
        Assert.AreEqual(copy, buyerInventory.Items.Single().InventoryItemId);
        Assert.AreEqual(2500, buyerInventory.Items.Single().AcquiredPriceCents);
        Assert.AreEqual(0, sellerInventory.ItemCount);

        // Money is conserved: buyer paid = seller received + platform fee.
        await using var context = fixture.Database.CreateContext();
        var lines = await context.WalletTransactions.Where(t => t.ReferenceId == listing.ListingId).ToListAsync();
        Assert.AreEqual(0, lines.Sum(t => t.AmountCents) + fee);
        Assert.AreEqual(fee, lines.Single(t => t.Type == WalletTransactionType.MarketSale).FeeCents);
    }

    [TestMethod]
    public async Task Sale_CannotHappenTwice()
    {
        var copy = await GiveItemToSellerAsync();
        var listing = (await ListAsync(copy, 2500)).Value!;
        var otherBuyer = await fixture.Database.AddUserAsync("outro");
        await fixture.Database.FundAsync(buyer, 3000, fixture.NowUtc);
        await fixture.Database.FundAsync(otherBuyer, 3000, fixture.NowUtc);

        await fixture.WithMarketAsync(market => market.BuyListingAsync(buyer, listing.ListingId, default));
        var second = await fixture.WithMarketAsync(market => market.BuyListingAsync(otherBuyer, listing.ListingId, default));

        Assert.AreEqual(ServiceResultStatus.Conflict, second.Status);
        Assert.AreEqual(3000, await fixture.Database.BalanceAsync(otherBuyer));
    }

    [TestMethod]
    public async Task Sale_WithoutBalance_LeavesListingAndItemUntouched()
    {
        var copy = await GiveItemToSellerAsync();
        var listing = (await ListAsync(copy, 2500)).Value!;
        await fixture.Database.FundAsync(buyer, 100, fixture.NowUtc);

        var result = await fixture.WithMarketAsync(market => market.BuyListingAsync(buyer, listing.ListingId, default));

        Assert.AreEqual(ServiceResultStatus.InsufficientFunds, result.Status);
        var listings = await fixture.WithMarketAsync(market => market.ListListingsAsync(null, "turbo", default));
        Assert.HasCount(1, listings);
        var sellerInventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));
        Assert.AreEqual(InventoryItemStatus.Listed, sellerInventory.Items.Single().Status);
    }

    [TestMethod]
    public async Task Buying_OwnListing_IsRejected()
    {
        var copy = await GiveItemToSellerAsync();
        var listing = (await ListAsync(copy, 2500)).Value!;
        await fixture.Database.FundAsync(seller, 3000, fixture.NowUtc);

        var result = await fixture.WithMarketAsync(market => market.BuyListingAsync(seller, listing.ListingId, default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
    }

    [TestMethod]
    public async Task CancelledListing_FreesTheItemAndCannotBeBought()
    {
        var copy = await GiveItemToSellerAsync();
        var listing = (await ListAsync(copy, 2500)).Value!;
        await fixture.Database.FundAsync(buyer, 3000, fixture.NowUtc);

        var cancelled = await fixture.WithMarketAsync(market => market.CancelListingAsync(seller, listing.ListingId, default));
        var bought = await fixture.WithMarketAsync(market => market.BuyListingAsync(buyer, listing.ListingId, default));

        Assert.AreEqual(MarketListingStatus.Cancelled, cancelled.Value!.Status);
        Assert.AreEqual(ServiceResultStatus.Conflict, bought.Status);
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));
        Assert.AreEqual(InventoryItemStatus.Owned, inventory.Items.Single().Status);
    }

    [TestMethod]
    public async Task ReferenceValueChange_IsRecordedAndChangesInventoryValue()
    {
        await GiveItemToSellerAsync();

        var updated = await fixture.WithMarketAsync(market => market.UpdateReferencePriceAsync("turbo", 2500, Guid.NewGuid(), default));
        var history = await fixture.WithMarketAsync(market => market.GetItemHistoryAsync(seller, "turbo", 60, default));
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(seller, default));

        Assert.AreEqual(25.0m, updated.Value!.Change7dPercent); // 2000 -> 2500
        Assert.HasCount(2, history!.History);
        Assert.AreEqual("AdminUpdate", history.History[^1].Reason);
        Assert.AreEqual(2500, inventory.TotalValueCents);
        Assert.AreEqual(1, history.Item.OwnedCount);
    }

    [TestMethod]
    public async Task Change7d_UsesTheValueInForceSevenDaysAgo()
    {
        // 30 days ago: 2000 (initial). 10 days ago: 1600. Today: 2000 -> +25% over the 7-day baseline of 1600.
        await using (var context = fixture.Database.CreateContext())
        {
            context.GameItemPriceHistory.Add(new GameItemPriceHistory
            {
                ItemId = itemId,
                PriceCents = 1600,
                Reason = "AdminUpdate",
                RecordedAtUtc = fixture.NowUtc.AddDays(-10)
            });
            await context.SaveChangesAsync();
        }

        var items = await fixture.WithMarketAsync(market => market.ListItemsAsync(null, default));

        Assert.AreEqual(25.0m, items.Single().Change7dPercent);
    }

    [TestMethod]
    public async Task Store_StopsSellingWhenTheEditionSellsOut()
    {
        var gameId = await fixture.Database.AddGameAsync("outro-jogo", 0);
        await fixture.Database.AddItemAsync(gameId, "edicao-limitada", 1000, fixture.NowUtc, maxSupply: 1);
        await fixture.Database.FundAsync(seller, 5000, fixture.NowUtc);
        await fixture.Database.FundAsync(buyer, 5000, fixture.NowUtc);

        var first = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "edicao-limitada", default));
        var second = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(buyer, "edicao-limitada", default));
        var item = (await fixture.WithMarketAsync(market => market.ListItemsAsync(buyer, default))).Single(i => i.Slug == "edicao-limitada");

        Assert.AreEqual(ServiceResultStatus.Created, first.Status);
        Assert.AreEqual(ServiceResultStatus.Conflict, second.Status);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(buyer));
        Assert.AreEqual(0, item.RemainingInStore);
        Assert.IsFalse(item.IsSoldInStore);
    }

    [TestMethod]
    public async Task Store_FailedPaymentDoesNotConsumeStock()
    {
        var gameId = await fixture.Database.AddGameAsync("outro-jogo", 0);
        await fixture.Database.AddItemAsync(gameId, "edicao-limitada", 1000, fixture.NowUtc, maxSupply: 1);
        await fixture.Database.FundAsync(seller, 5000, fixture.NowUtc);

        var broke = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(buyer, "edicao-limitada", default));
        var paid = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "edicao-limitada", default));

        Assert.AreEqual(ServiceResultStatus.InsufficientFunds, broke.Status);
        Assert.AreEqual(ServiceResultStatus.Created, paid.Status);
    }

    [TestMethod]
    public async Task Quote_FollowsTheMedianOfPlayerSales_UpAndDown()
    {
        var gameId = await fixture.Database.AddGameAsync("outro-jogo", 0);
        await fixture.Database.AddItemAsync(gameId, "cotado", 2000, fixture.NowUtc.AddDays(-30));

        await SellAsync("cotado", 3000); // quote 3000 (up from the 2000 launch price)
        var afterRise = await ItemAsync("cotado");
        await SellAsync("cotado", 2600); // median(3000, 2600) = 2800
        await SellAsync("cotado", 1400); // median(3000, 2600, 1400) = 2600: one cheap sale barely moves it
        var afterFall = await ItemAsync("cotado");

        Assert.AreEqual(3000, afterRise.CurrentPriceCents);
        Assert.IsTrue(afterRise.HasMarketQuote);
        Assert.AreEqual(50.0m, afterRise.Change7dPercent); // vs the 2000 value in force 7 days ago
        Assert.AreEqual(2600, afterFall.CurrentPriceCents);
        Assert.AreEqual(2000, afterFall.ReferencePriceCents); // the store keeps its launch price
        Assert.AreEqual(3, afterFall.SalesInWindow);
        Assert.AreEqual(1400, afterFall.LastSalePriceCents);

        var history = await fixture.WithMarketAsync(market => market.GetItemHistoryAsync(null, "cotado", 60, default));
        CollectionAssert.AreEqual(new[] { 2000, 3000, 2800, 2600 }, history!.History.Select(point => point.PriceCents).ToArray());
    }

    [TestMethod]
    public async Task Quote_RevaluesInventoriesAndIgnoresLaterLaunchPriceChanges()
    {
        var gameId = await fixture.Database.AddGameAsync("outro-jogo", 0);
        await fixture.Database.AddItemAsync(gameId, "cotado", 2000, fixture.NowUtc.AddDays(-30));
        await SellAsync("cotado", 3000);
        var holder = await fixture.Database.AddUserAsync("holder");
        await fixture.Database.FundAsync(holder, 2000, fixture.NowUtc);
        await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(holder, "cotado", default));

        await fixture.WithMarketAsync(market => market.UpdateReferencePriceAsync("cotado", 1000, Guid.NewGuid(), default));
        var inventory = await fixture.WithMarketAsync(market => market.GetInventoryAsync(holder, default));
        var item = await ItemAsync("cotado");

        Assert.AreEqual(3000, inventory.TotalValueCents); // valued at the quote, not the 2000 paid in the store
        Assert.AreEqual(3000, item.CurrentPriceCents);
        Assert.AreEqual(1000, item.ReferencePriceCents);
    }

    [TestMethod]
    public async Task ListingBounds_FollowTheQuote()
    {
        var gameId = await fixture.Database.AddGameAsync("outro-jogo", 0);
        await fixture.Database.AddItemAsync(gameId, "cotado", 2000, fixture.NowUtc.AddDays(-30));
        await SellAsync("cotado", 6000); // quote 6000 -> allowed 3000..18000

        await fixture.Database.FundAsync(seller, 2000, fixture.NowUtc);
        var copy = (await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "cotado", default))).Value!.Item.InventoryItemId;
        var tooCheap = await fixture.WithMarketAsync(market => market.CreateListingAsync(seller, copy, 2999, default));
        var allowed = await fixture.WithMarketAsync(market => market.CreateListingAsync(seller, copy, 9000, default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, tooCheap.Status);
        Assert.AreEqual(ServiceResultStatus.Created, allowed.Status);
    }

    [TestMethod]
    [DataRow(new[] { 3000 }, 3000)]
    [DataRow(new[] { 1000, 3000 }, 2000)]
    [DataRow(new[] { 1, 2 }, 2)] // 1.5 rounds half up
    [DataRow(new[] { 1400, 3000, 2600 }, 2600)]
    public void Median_IsRobustToOutliers(int[] prices, int expected) =>
        Assert.AreEqual(expected, ItemMarketService.Median(prices));

    /// <summary>A fresh seller buys one copy from the store and a fresh buyer purchases it at the given price.</summary>
    private async Task SellAsync(string slug, int priceCents)
    {
        fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        var trader = await fixture.Database.AddUserAsync($"vend{Guid.NewGuid():N}"[..20]);
        var customer = await fixture.Database.AddUserAsync($"comp{Guid.NewGuid():N}"[..20]);
        await fixture.Database.FundAsync(trader, 100_000, fixture.NowUtc);
        await fixture.Database.FundAsync(customer, 100_000, fixture.NowUtc);
        var copy = (await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(trader, slug, default))).Value!.Item.InventoryItemId;
        var listing = await fixture.WithMarketAsync(market => market.CreateListingAsync(trader, copy, priceCents, default));
        Assert.AreEqual(ServiceResultStatus.Created, listing.Status, listing.Error);
        var bought = await fixture.WithMarketAsync(market => market.BuyListingAsync(customer, listing.Value!.ListingId, default));
        Assert.AreEqual(ServiceResultStatus.Ok, bought.Status, bought.Error);
    }

    private async Task<Plataforma.AuthApi.Contracts.GameItemResponse> ItemAsync(string slug) =>
        (await fixture.WithMarketAsync(market => market.ListItemsAsync(null, default))).Single(item => item.Slug == slug);

    private async Task<Guid> GiveItemToSellerAsync()
    {
        await fixture.Database.FundAsync(seller, 2000, fixture.NowUtc);
        var bought = await fixture.WithMarketAsync(market => market.BuyFromStoreAsync(seller, "turbo", default));
        return bought.Value!.Item.InventoryItemId;
    }

    private Task<ServiceResult<Plataforma.AuthApi.Contracts.MarketListingResponse>> ListAsync(Guid copy, int priceCents) =>
        fixture.WithMarketAsync(market => market.CreateListingAsync(seller, copy, priceCents, default));
}
