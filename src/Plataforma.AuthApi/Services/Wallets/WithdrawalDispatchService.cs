namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Periodically moves stalled payouts to review and, when the Woovi panel is the approval step
/// (<c>Wallet:PayoutMode=WooviPanel</c> and <c>Wallet:WithdrawalsRequireApproval=false</c>), forwards withdrawals
/// waiting in the platform to Woovi.
/// </summary>
public sealed class WithdrawalDispatchService(
    IServiceScopeFactory scopeFactory,
    ILogger<WithdrawalDispatchService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var wallets = scope.ServiceProvider.GetRequiredService<IWalletService>();
                await wallets.FlagStalledPayoutsAsync(stoppingToken);
                var sent = await wallets.DispatchPendingWithdrawalsAsync(stoppingToken);
                if (sent > 0)
                {
                    logger.LogInformation("Sent {Count} pending withdrawal(s) to Woovi for approval in the panel.", sent);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A failed round (database or network) must not stop the dispatcher; the next round retries.
                logger.LogError(exception, "Withdrawal dispatch round failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
