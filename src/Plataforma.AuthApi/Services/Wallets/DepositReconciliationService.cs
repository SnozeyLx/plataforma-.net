using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Periodically checks open Pix top-ups directly at Woovi and applies paid or expired charges, so the deposit
/// changes state (and the balance is credited) even when the webhook is late, lost or not registered.
/// The webhook stays the fast path; both use the same deduplication, so a deposit is never credited twice.
/// Disabled when <c>Payments:Woovi:ReconcileIntervalSeconds</c> is 0 or Pix is not configured.
/// </summary>
public sealed class DepositReconciliationService(
    IServiceScopeFactory scopeFactory,
    IOptions<WooviOptions> wooviOptions,
    ILogger<DepositReconciliationService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = wooviOptions.Value;
        if (!options.IsConfigured || options.ReconcileIntervalSeconds <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.ReconcileIntervalSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var wallets = scope.ServiceProvider.GetRequiredService<IWalletService>();
                var changed = await wallets.ReconcileOpenDepositsAsync(stoppingToken);
                if (changed > 0)
                {
                    logger.LogInformation("Updated {Count} Pix top-up(s) from their state at Woovi.", changed);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A failed round (database or network) must not stop the loop; the next round retries.
                logger.LogError(exception, "Pix top-up reconciliation round failed.");
            }
        }
    }
}
