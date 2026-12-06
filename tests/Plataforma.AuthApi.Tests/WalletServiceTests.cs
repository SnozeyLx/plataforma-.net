using Plataforma.AuthApi.Configuration;
using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class WalletServiceTests
{
    private WalletFixture fixture = null!;
    private Guid userId;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        fixture = new WalletFixture();
        userId = await fixture.Database.AddUserAsync("ana");
    }

    [TestCleanup]
    public void Cleanup() => fixture.Dispose();

    // ---------- Top-ups ----------

    [TestMethod]
    public async Task Deposit_CreatesPixChargeForTheRequestedAmount()
    {
        var result = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default));

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.AreEqual(WalletDepositStatus.Pending, result.Value!.Status);
        Assert.IsNotNull(result.Value.Pix);
        Assert.AreEqual(5000, fixture.Woovi.Charges.Single().ValueCents);
        Assert.AreEqual(result.Value.DepositId.ToString(), fixture.Woovi.Charges.Single().CorrelationId);
    }

    [TestMethod]
    public async Task Deposit_SameAmountTwice_ReusesTheOpenCharge()
    {
        var first = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default));
        var second = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default));

        Assert.AreEqual(first.Value!.DepositId, second.Value!.DepositId);
        Assert.HasCount(1, fixture.Woovi.Charges);
    }

    [TestMethod]
    public async Task Deposit_OutsideLimits_IsRejected()
    {
        var tooSmall = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 100, default));
        var tooLarge = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 10_000_000, default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, tooSmall.Status);
        Assert.AreEqual(ServiceResultStatus.ValidationFailed, tooLarge.Status);
        Assert.IsEmpty(fixture.Woovi.Charges);
    }

    [TestMethod]
    public async Task Deposit_WithoutAppId_IsUnavailable()
    {
        fixture.WooviOptions.AppId = "";

        var result = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default));

        Assert.AreEqual(ServiceResultStatus.Unavailable, result.Status);
    }

    [TestMethod]
    public async Task ChargeCompleted_CreditsTheBalanceOnce()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;

        var first = await ProcessAsync(ChargeCompleted(deposit.DepositId, 5000));
        var retry = await ProcessAsync(ChargeCompleted(deposit.DepositId, 5000));

        Assert.AreEqual("Credited", first.Detail);
        Assert.AreEqual(WebhookProcessingOutcome.Duplicate, retry.Outcome);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
        var current = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        Assert.AreEqual(WalletDepositStatus.Completed, current!.Status);
    }

    [TestMethod]
    public async Task ChargeCompleted_WithWrongAmount_CreditsNothing()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;

        var result = await ProcessAsync(ChargeCompleted(deposit.DepositId, 50));

        Assert.AreEqual("AmountMismatch", result.Detail);
        Assert.AreEqual(0, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task ChargeCompleted_FromProduction_IsIgnoredInSandbox()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;

        var result = await ProcessAsync(ChargeCompleted(deposit.DepositId, 5000) with { Environment = "PRODUCTION" });

        Assert.AreEqual(WebhookProcessingOutcome.Ignored, result.Outcome);
        Assert.AreEqual(0, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task ChargeCompleted_AfterExpiry_StillCreditsBecauseMoneyArrived()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;
        await ProcessAsync(Event(WooviWebhookEvent.ChargeExpired, charge: deposit.DepositId.ToString()));

        var result = await ProcessAsync(ChargeCompleted(deposit.DepositId, 5000));

        Assert.AreEqual("Credited", result.Detail);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
    }

    // ---------- Reconciliation with Woovi (webhook missing) ----------

    [TestMethod]
    public async Task Reconcile_PaidChargeWithoutWebhook_CreditsOnce_AndLateWebhookIsDuplicate()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;
        fixture.Woovi.ChargeStatuses[deposit.DepositId.ToString()] = "COMPLETED";

        var changed = await ReconcileAsync();
        var lookupsAfterFirstRound = fixture.Woovi.ChargeLookups.Count;
        var again = await ReconcileAsync();
        var lateWebhook = await ProcessAsync(ChargeCompleted(deposit.DepositId, 5000));

        Assert.AreEqual(1, changed);
        Assert.AreEqual(0, again);
        Assert.HasCount(lookupsAfterFirstRound, fixture.Woovi.ChargeLookups, "A settled deposit must not be asked again.");
        Assert.AreEqual(WebhookProcessingOutcome.Duplicate, lateWebhook.Outcome);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
        var current = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        Assert.AreEqual(WalletDepositStatus.Completed, current!.Status);
    }

    [TestMethod]
    public async Task Reconcile_AfterWebhookCredited_DoesNotAskWoovi()
    {
        var deposit = await CompletedDepositAsync(5000);
        fixture.Woovi.ChargeStatuses[deposit.ToString()] = "COMPLETED";

        var changed = await ReconcileAsync();

        Assert.AreEqual(0, changed);
        Assert.IsEmpty(fixture.Woovi.ChargeLookups);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Reconcile_ActiveCharge_StaysPendingAndIsCheckedAgain()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;

        var first = await ReconcileAsync();
        var second = await ReconcileAsync();

        Assert.AreEqual(0, first + second);
        Assert.HasCount(2, fixture.Woovi.ChargeLookups);
        var current = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        Assert.AreEqual(WalletDepositStatus.Pending, current!.Status);
    }

    [TestMethod]
    public async Task Reconcile_ExpiredAtWoovi_MarksExpiredAndStopsAsking()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;
        fixture.Woovi.ChargeStatuses[deposit.DepositId.ToString()] = "EXPIRED";

        var changed = await ReconcileAsync();
        await ReconcileAsync();

        Assert.AreEqual(1, changed);
        Assert.HasCount(1, fixture.Woovi.ChargeLookups);
        var current = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        Assert.AreEqual(WalletDepositStatus.Expired, current!.Status);
        Assert.AreEqual(0, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Reconcile_PaidJustBeforeLocalExpiry_StillCredits()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;
        fixture.Clock.Advance(TimeSpan.FromSeconds(fixture.WooviOptions.ChargeExpiresInSeconds + 5));
        var locallyExpired = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        fixture.Woovi.ChargeStatuses[deposit.DepositId.ToString()] = "COMPLETED";

        var changed = await ReconcileAsync();

        Assert.AreEqual(WalletDepositStatus.Expired, locallyExpired!.Status);
        Assert.AreEqual(1, changed);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Reconcile_WooviUnreachable_KeepsPending()
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default))).Value!;
        fixture.Woovi.FailChargeLookups = true;

        var changed = await ReconcileAsync();

        Assert.AreEqual(0, changed);
        var current = await fixture.WithWalletAsync(wallet => wallet.GetDepositAsync(userId, deposit.DepositId, default));
        Assert.AreEqual(WalletDepositStatus.Pending, current!.Status);
    }

    [TestMethod]
    public async Task DepositRefund_DebitsTheBalance()
    {
        var deposit = await CompletedDepositAsync(5000);

        var result = await ProcessAsync(Event(WooviWebhookEvent.RefundSentConfirmed, charge: deposit.ToString(), refundValue: 5000, refundId: "r1"));

        Assert.AreEqual("Refunded", result.Detail);
        Assert.AreEqual(0, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task DepositRefund_AfterBalanceWasSpent_GoesToReviewWithoutNegativeBalance()
    {
        var deposit = await CompletedDepositAsync(5000);
        await fixture.Database.AddGameAsync("jogo", 4000);
        await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["jogo"], default));

        var result = await ProcessAsync(Event(WooviWebhookEvent.RefundSentConfirmed, charge: deposit.ToString(), refundValue: 5000, refundId: "r1"));

        Assert.AreEqual("RefundNeedsReview", result.Detail);
        Assert.AreEqual(1000, await fixture.Database.BalanceAsync(userId));
    }

    // ---------- Withdrawals ----------

    [TestMethod]
    public async Task Withdrawal_ReservesTheAmountAndWaitsForApproval()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);

        var result = await RequestWithdrawalAsync(3000);

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.AreEqual(WalletWithdrawalStatus.PendingApproval, result.Value!.Status);
        Assert.AreEqual("***.456.789-**", result.Value.PixKeyMasked);
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId));
        Assert.IsEmpty(fixture.Woovi.Payments);
    }

    [TestMethod]
    public async Task Withdrawal_BeyondBalance_IsRefused()
    {
        await fixture.Database.FundAsync(userId, 2000, fixture.NowUtc);

        var result = await RequestWithdrawalAsync(3000);

        Assert.AreEqual(ServiceResultStatus.InsufficientFunds, result.Status);
        Assert.AreEqual(2000, await fixture.Database.BalanceAsync(userId));
        await using var context = fixture.Database.CreateContext();
        Assert.AreEqual(0, await context.WalletWithdrawals.CountAsync());
    }

    [TestMethod]
    public async Task Withdrawal_WithInvalidCpf_IsRejected()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);

        var result = await fixture.WithWalletAsync(wallet => wallet.RequestWithdrawalAsync(userId, 3000, "123.456.789-00", "CPF", default));

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
    }

    [TestMethod]
    public async Task ParallelWithdrawals_CannotExceedTheDailyLimit()
    {
        TestDatabase.RequireMySqlForConcurrency();
        fixture.Rules.DailyWithdrawalLimitCents = 5000;
        await fixture.Database.FundAsync(userId, 20_000, fixture.NowUtc);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => RequestWithdrawalAsync(2000))));

        Assert.AreEqual(2, results.Count(result => result.Status is ServiceResultStatus.Created or ServiceResultStatus.Ok));
        Assert.AreEqual(16_000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Withdrawal_AboveDailyLimit_IsRejected()
    {
        fixture.Rules.DailyWithdrawalLimitCents = 5000;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        await RequestWithdrawalAsync(3000);

        var result = await RequestWithdrawalAsync(3000);

        Assert.AreEqual(ServiceResultStatus.ValidationFailed, result.Status);
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task ApprovedWithdrawal_IsPaidAndConfirmedByWebhook()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var admin = await fixture.Database.AddUserAsync("admin");
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;

        var approved = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, admin, null, default));
        var payment = fixture.Woovi.Payments.Single();
        var confirmed = await ProcessAsync(Event(WooviWebhookEvent.MovementConfirmed, payment: payment.CorrelationId, paymentValue: 3000));

        Assert.AreEqual(WalletWithdrawalStatus.Processing, approved.Value!.Status);
        Assert.AreEqual("12345678909", payment.PixKey);
        Assert.AreEqual("CPF", payment.PixKeyType);
        Assert.IsTrue(payment.AutoApprove);
        Assert.AreEqual("Completed", confirmed.Detail);
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task PayoutStuckBeforeReachingWoovi_GoesToReviewWithoutRefund()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var admin = await fixture.Database.AddUserAsync("admin");
        var sent = (await RequestWithdrawalAsync(3000)).Value!;
        await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(sent.WithdrawalId, admin, null, default));
        // Simulates a crash between the status change and the Woovi call.
        var stuck = (await RequestWithdrawalAsync(2000)).Value!;
        await using (var context = fixture.Database.CreateContext())
        {
            await context.WalletWithdrawals
                .Where(entry => entry.Id == stuck.WithdrawalId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.Status, WalletWithdrawalStatus.Processing));
        }

        var tooEarly = await fixture.WithWalletAsync(wallet => wallet.FlagStalledPayoutsAsync(default));
        fixture.Clock.Advance(WalletService.StalledPayoutAfter + TimeSpan.FromMinutes(1));
        var flagged = await fixture.WithWalletAsync(wallet => wallet.FlagStalledPayoutsAsync(default));

        Assert.AreEqual(0, tooEarly);
        Assert.AreEqual(1, flagged);
        await using var check = fixture.Database.CreateContext();
        var rows = await check.WalletWithdrawals.AsNoTracking().ToDictionaryAsync(entry => entry.Id);
        Assert.AreEqual(WalletWithdrawalStatus.Processing, rows[sent.WithdrawalId].Status);
        Assert.IsNotNull(rows[sent.WithdrawalId].PayoutRequestedAtUtc);
        Assert.AreEqual(WalletWithdrawalStatus.RequiresReview, rows[stuck.WithdrawalId].Status);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId)); // never refunded automatically
        var summary = await fixture.WithWalletAsync(wallet => wallet.GetSummaryAsync(userId, default));
        Assert.AreEqual(5000, summary.PendingWithdrawalCents); // one in Processing, one in review
    }

    [TestMethod]
    public async Task FailedPayout_ReturnsTheMoneyOnce()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;
        await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), null, default));

        await ProcessAsync(Event(WooviWebhookEvent.MovementFailed, payment: withdrawal.WithdrawalId.ToString(), failure: "Chave inexistente"));
        var retry = await ProcessAsync(Event(WooviWebhookEvent.MovementFailed, payment: withdrawal.WithdrawalId.ToString()));

        Assert.AreEqual(WebhookProcessingOutcome.Duplicate, retry.Outcome);
        Assert.AreEqual(10_000, await fixture.Database.BalanceAsync(userId));
        var list = await fixture.WithWalletAsync(wallet => wallet.ListWithdrawalsAsync(userId, default));
        Assert.AreEqual(WalletWithdrawalStatus.Failed, list.Single().Status);
        Assert.AreEqual("Chave inexistente", list.Single().FailureReason);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ChargeFailure_ShowsWooviReasonOnlyInDebugMode(bool exposeErrors)
    {
        fixture.WooviOptions.ExposeProviderErrors = exposeErrors;
        fixture.Woovi.FailCharges = true;

        var result = await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, 5000, default));

        Assert.AreEqual(ServiceResultStatus.ProviderError, result.Status);
        Assert.AreEqual(exposeErrors, result.Error!.Contains("[debug: simulated]", StringComparison.Ordinal));
        Assert.DoesNotContain("test-app", result.Error);
    }

    [TestMethod]
    public async Task PayoutRefusedByWoovi_IsReversedImmediately()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;
        fixture.Woovi.PayoutMode = FakePayoutMode.Reject;

        var result = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), null, default));

        Assert.AreEqual(ServiceResultStatus.ProviderError, result.Status);
        Assert.AreEqual(10_000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task PayoutWithoutAnswer_GoesToReviewAndKeepsTheMoneyReserved()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;
        fixture.Woovi.PayoutMode = FakePayoutMode.Timeout;

        await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), null, default));

        // The Pix may have been sent: returning the money now could pay the player twice.
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId));
        var list = await fixture.WithWalletAsync(wallet => wallet.ListWithdrawalsAsync(userId, default));
        Assert.AreEqual(WalletWithdrawalStatus.RequiresReview, list.Single().Status);
    }

    [TestMethod]
    public async Task RejectedWithdrawal_ReturnsTheMoneyAndCannotBeApprovedLater()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;

        var rejected = await fixture.WithWalletAsync(wallet => wallet.RejectWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), "Conta em análise", default));
        var approveAfter = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), null, default));

        Assert.AreEqual(WalletWithdrawalStatus.Rejected, rejected.Value!.Status);
        Assert.AreEqual(ServiceResultStatus.Conflict, approveAfter.Status);
        Assert.AreEqual(10_000, await fixture.Database.BalanceAsync(userId));
        Assert.IsEmpty(fixture.Woovi.Payments);
    }

    [TestMethod]
    public async Task WithoutApprovalRule_WithdrawalIsSentAtOnce()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPayoutMode;
        fixture.Rules.WithdrawalsRequireApproval = false;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);

        var result = await RequestWithdrawalAsync(3000);

        Assert.AreEqual(WalletWithdrawalStatus.Processing, result.Value!.Status);
        Assert.HasCount(1, fixture.Woovi.Payments);
    }

    [TestMethod]
    public async Task AdminReview_ShowsRecentDepositsForFraudChecks()
    {
        await CompletedDepositAsync(5000);
        await RequestWithdrawalAsync(3000);

        var queue = await fixture.WithWalletAsync(wallet => wallet.ListWithdrawalsForReviewAsync(WalletWithdrawalStatus.PendingApproval, default));

        Assert.AreEqual(5000, queue.Single().DepositedLast30DaysCents);
        Assert.AreEqual(2000, queue.Single().CurrentBalanceCents);
    }

    [TestMethod]
    public async Task ManualPayout_MarksPaidWithoutCallingWoovi()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var withdrawal = (await RequestWithdrawalAsync(3000)).Value!;

        var paid = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(withdrawal.WithdrawalId, Guid.NewGuid(), " E2E-PAINEL-123 ", default));

        Assert.AreEqual(WalletWithdrawalStatus.Completed, paid.Value!.Status);
        Assert.IsEmpty(fixture.Woovi.Payments);
        // The amount left the balance when the withdrawal was requested; paying it does not move money again.
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId));
        await using var context = fixture.Database.CreateContext();
        var stored = await context.WalletWithdrawals.SingleAsync();
        Assert.AreEqual("E2E-PAINEL-123", stored.ProviderEndToEndId);
        Assert.IsNotNull(stored.ReviewedByUserId);
        Assert.AreEqual(1, await context.UserNotifications.CountAsync(n => n.Title == "Saque concluído"));
    }

    [TestMethod]
    public async Task ManualPayout_CannotBeMarkedTwiceOrAfterRejection()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        var first = (await RequestWithdrawalAsync(3000)).Value!;
        var second = (await RequestWithdrawalAsync(2000)).Value!;

        await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(first.WithdrawalId, Guid.NewGuid(), null, default));
        var again = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(first.WithdrawalId, Guid.NewGuid(), null, default));
        await fixture.WithWalletAsync(wallet => wallet.RejectWithdrawalAsync(second.WithdrawalId, Guid.NewGuid(), "Chave de terceiro", default));
        var afterReject = await fixture.WithWalletAsync(wallet => wallet.ApproveWithdrawalAsync(second.WithdrawalId, Guid.NewGuid(), null, default));

        Assert.AreEqual(ServiceResultStatus.Conflict, again.Status);
        Assert.AreEqual(ServiceResultStatus.Conflict, afterReject.Status);
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId)); // 10000 - 3000 paid; 2000 returned
    }

    [TestMethod]
    public async Task ManualPayout_DoesNotNeedTheWooviAppId()
    {
        fixture.WooviOptions.AppId = "";
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);

        var result = await RequestWithdrawalAsync(3000);
        var summary = await fixture.WithWalletAsync(wallet => wallet.GetSummaryAsync(userId, default));

        Assert.AreEqual(ServiceResultStatus.Created, result.Status);
        Assert.IsTrue(summary.Limits.WithdrawalsEnabled);
        Assert.AreEqual(WalletOptions.ManualPayoutMode, summary.Limits.PayoutMode);
    }

    [TestMethod]
    public async Task WooviPanelPayout_CreatesPendingPaymentAndRemovalReturnsTheMoney()
    {
        fixture.Rules.PayoutMode = WalletOptions.WooviPanelPayoutMode;
        fixture.Rules.WithdrawalsRequireApproval = false;
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);

        var removed = (await RequestWithdrawalAsync(3000)).Value!;
        var approved = (await RequestWithdrawalAsync(2000)).Value!;

        // Both went to Woovi at request time, waiting for approval in the panel (no auto-approve).
        Assert.HasCount(2, fixture.Woovi.Payments);
        Assert.IsTrue(fixture.Woovi.Payments.All(payment => !payment.AutoApprove));
        Assert.AreEqual(WalletWithdrawalStatus.Processing, removed.Status);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));

        await ProcessAsync(Event(WooviWebhookEvent.MovementRemoved, payment: removed.WithdrawalId.ToString()));
        await ProcessAsync(Event(WooviWebhookEvent.MovementConfirmed, payment: approved.WithdrawalId.ToString(), paymentValue: 2000));

        Assert.AreEqual(8000, await fixture.Database.BalanceAsync(userId)); // 3000 returned, 2000 paid out
        var list = await fixture.WithWalletAsync(wallet => wallet.ListWithdrawalsAsync(userId, default));
        Assert.AreEqual(WalletWithdrawalStatus.Failed, list.Single(w => w.WithdrawalId == removed.WithdrawalId).Status);
        Assert.AreEqual(WalletWithdrawalStatus.Completed, list.Single(w => w.WithdrawalId == approved.WithdrawalId).Status);
    }

    [TestMethod]
    public async Task Dispatcher_SendsOldPendingWithdrawalsToTheWooviPanelOnlyInThatMode()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        await RequestWithdrawalAsync(3000); // created while approval was required (Manual mode)

        var inManualMode = await fixture.WithWalletAsync(wallet => wallet.DispatchPendingWithdrawalsAsync(default));
        fixture.Rules.PayoutMode = WalletOptions.WooviPanelPayoutMode;
        fixture.Rules.WithdrawalsRequireApproval = false;
        var inPanelMode = await fixture.WithWalletAsync(wallet => wallet.DispatchPendingWithdrawalsAsync(default));
        var again = await fixture.WithWalletAsync(wallet => wallet.DispatchPendingWithdrawalsAsync(default));

        Assert.AreEqual(0, inManualMode);
        Assert.AreEqual(1, inPanelMode);
        Assert.AreEqual(0, again);
        Assert.IsFalse(fixture.Woovi.Payments.Single().AutoApprove);
        Assert.AreEqual(7000, await fixture.Database.BalanceAsync(userId)); // nothing leaves the balance twice
    }

    // ---------- Games bought with balance ----------

    [TestMethod]
    public async Task GamePurchase_DebitsAndGrants()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        await fixture.Database.AddGameAsync("ecos", 11990, discountPercent: 25);

        var result = await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["ecos"], default));

        Assert.AreEqual(ServiceResultStatus.Ok, result.Status);
        Assert.AreEqual(8993, result.Value!.TotalCents);
        Assert.AreEqual(10_000 - 8993, await fixture.Database.BalanceAsync(userId));
        await using var context = fixture.Database.CreateContext();
        Assert.AreEqual(WalletService.WalletPurchaseGrantType, (await context.GameEntitlements.SingleAsync()).GrantType);
    }

    [TestMethod]
    public async Task GamePurchase_WithoutBalance_GrantsNothing()
    {
        await fixture.Database.FundAsync(userId, 1000, fixture.NowUtc);
        await fixture.Database.AddGameAsync("ecos", 5000);

        var result = await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["ecos"], default));

        Assert.AreEqual(ServiceResultStatus.InsufficientFunds, result.Status);
        Assert.AreEqual(1000, await fixture.Database.BalanceAsync(userId));
        await using var context = fixture.Database.CreateContext();
        Assert.AreEqual(0, await context.GameEntitlements.CountAsync());
    }

    [TestMethod]
    public async Task GamePurchase_OfOwnedGame_IsAConflictAndChargesNothing()
    {
        await fixture.Database.FundAsync(userId, 10_000, fixture.NowUtc);
        await fixture.Database.AddGameAsync("ecos", 5000);
        await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["ecos"], default));

        var again = await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["ecos"], default));

        Assert.AreEqual(ServiceResultStatus.Conflict, again.Status);
        Assert.AreEqual(5000, await fixture.Database.BalanceAsync(userId));
    }

    [TestMethod]
    public async Task Summary_AndStatement_ReflectEveryMovement()
    {
        await CompletedDepositAsync(5000);
        await fixture.Database.AddGameAsync("ecos", 2000);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        await fixture.WithWalletAsync(wallet => wallet.PurchaseGamesAsync(userId, ["ecos"], default));

        var summary = await fixture.WithWalletAsync(wallet => wallet.GetSummaryAsync(userId, default));
        var statement = await fixture.WithWalletAsync(wallet => wallet.ListTransactionsAsync(userId, 10, null, default));

        Assert.AreEqual(3000, summary.BalanceCents);
        Assert.HasCount(2, statement);
        Assert.AreEqual(WalletTransactionType.GamePurchase, statement[0].Type);
        Assert.AreEqual(-2000, statement[0].AmountCents);
        Assert.AreEqual(3000, statement[0].BalanceAfterCents);
        Assert.AreEqual(WalletTransactionType.Deposit, statement[1].Type);
    }

    private async Task<Guid> CompletedDepositAsync(int cents)
    {
        var deposit = (await fixture.WithWalletAsync(wallet => wallet.CreateDepositAsync(userId, cents, default))).Value!;
        await ProcessAsync(ChargeCompleted(deposit.DepositId, cents));
        return deposit.DepositId;
    }

    private Task<ServiceResult<Plataforma.AuthApi.Contracts.WalletWithdrawalResponse>> RequestWithdrawalAsync(int cents) =>
        fixture.WithWalletAsync(wallet => wallet.RequestWithdrawalAsync(userId, cents, "123.456.789-09", "CPF", default));

    private Task<int> ReconcileAsync() =>
        fixture.WithWalletAsync(wallet => wallet.ReconcileOpenDepositsAsync(default));

    private Task<WebhookProcessingResult> ProcessAsync(WooviWebhookEvent webhookEvent) =>
        fixture.WithWalletAsync(wallet => wallet.ProcessWooviWebhookAsync(webhookEvent, default));

    private static WooviWebhookEvent ChargeCompleted(Guid depositId, int paidCents) =>
        Event(WooviWebhookEvent.ChargeCompleted, charge: depositId.ToString(), chargeValue: paidCents, pixValue: paidCents, chargeStatus: "COMPLETED");

    private static WooviWebhookEvent Event(
        string type,
        string? charge = null,
        int? chargeValue = null,
        int? pixValue = null,
        string? chargeStatus = null,
        string? refundId = null,
        int? refundValue = null,
        string? payment = null,
        int? paymentValue = null,
        string? failure = null) =>
        new(type, "TESTING", charge, chargeStatus, chargeValue, pixValue, "tx-1", refundId, refundValue, payment, paymentValue, failure, false);
}
