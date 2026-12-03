using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class WalletLedgerTests
{
    private TestDatabase database = null!;
    private Guid userId;
    private readonly ManualTimeProvider clock = new(WalletFixture.Start);

    [TestInitialize]
    public async Task InitializeAsync()
    {
        database = new TestDatabase();
        userId = await database.AddUserAsync("ana");
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    [TestMethod]
    public async Task Credit_CreatesWalletAndStatementLine()
    {
        var result = await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 5000, "Recarga", "k1"));

        Assert.AreEqual(LedgerPostStatus.Applied, result.Status);
        Assert.AreEqual(5000, result.BalanceCents);
        await using var context = database.CreateContext();
        var line = await context.WalletTransactions.SingleAsync();
        Assert.AreEqual(5000, line.BalanceAfterCents);
    }

    [TestMethod]
    public async Task Debit_BeyondBalance_IsRefusedAndWritesNothing()
    {
        await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 1000, "Recarga", "k1"));

        var result = await PostAsync(new LedgerEntry(userId, WalletTransactionType.GamePurchase, -1001, "Compra", "k2"));

        Assert.AreEqual(LedgerPostStatus.InsufficientFunds, result.Status);
        Assert.AreEqual(1000, await database.BalanceAsync(userId));
        await using var context = database.CreateContext();
        Assert.AreEqual(1, await context.WalletTransactions.CountAsync());
    }

    [TestMethod]
    public async Task Debit_OfExactBalance_LeavesZero()
    {
        await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 1000, "Recarga", "k1"));

        var result = await PostAsync(new LedgerEntry(userId, WalletTransactionType.GamePurchase, -1000, "Compra", "k2"));

        Assert.AreEqual(LedgerPostStatus.Applied, result.Status);
        Assert.AreEqual(0, result.BalanceCents);
    }

    [TestMethod]
    public async Task SameIdempotencyKey_MovesMoneyOnce()
    {
        await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 1000, "Recarga", "deposit:1"));

        var retry = await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 1000, "Recarga", "deposit:1"));

        Assert.AreEqual(LedgerPostStatus.AlreadyApplied, retry.Status);
        Assert.AreEqual(1000, await database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Posting_OutsideTransaction_IsRejected()
    {
        await using var context = database.CreateContext();
        var ledger = new WalletLedger(context, clock);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => ledger.PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 1, "x", "k"), default));
    }

    [TestMethod]
    public async Task Database_RejectsNegativeBalanceEvenWithoutTheLedger()
    {
        await PostAsync(new LedgerEntry(userId, WalletTransactionType.Deposit, 100, "Recarga", "k1"));
        await using var context = database.CreateContext();

        await Assert.ThrowsAsync<Exception>(() => context.Wallets
            .Where(wallet => wallet.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(wallet => wallet.BalanceCents, -1)));
    }

    private async Task<LedgerPostResult> PostAsync(LedgerEntry entry)
    {
        await using var context = database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var result = await new WalletLedger(context, clock).PostAsync(entry, default);
        await transaction.CommitAsync();
        return result;
    }
}
