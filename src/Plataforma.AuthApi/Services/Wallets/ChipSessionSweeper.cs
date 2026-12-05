namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Pays back chip table sessions the game server stopped reporting (server crash or lost connection): after
/// <see cref="MaxIdle"/> without a hand or heartbeat, the player gets the last settled stack back as chips.
/// </summary>
public sealed class ChipSessionSweeper(
    IServiceScopeFactory scopeFactory,
    ILogger<ChipSessionSweeper> logger) : BackgroundService
{
    /// <summary>How long a session may go unreported before it is closed.</summary>
    public static readonly TimeSpan MaxIdle = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var chips = scope.ServiceProvider.GetRequiredService<IChipTableService>();
                var swept = await chips.SweepStaleSessionsAsync(MaxIdle, stoppingToken);
                if (swept > 0)
                {
                    logger.LogWarning("Closed {Count} stale chip table session(s) and paid the last settled stacks.", swept);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Chip session sweep failed.");
            }
        }
    }
}
