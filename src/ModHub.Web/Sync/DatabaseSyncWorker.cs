using Microsoft.Extensions.Options;
using ModHub.Web.Options;

namespace ModHub.Web.Sync;

public sealed class DatabaseSyncWorker(
    IDatabaseSyncService sync,
    IOptions<SiteOptions> options,
    ILogger<DatabaseSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.SyncIntervalMinutes));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                var result = await sync.SyncAsync(ct: stoppingToken);
                if (!result.IsSuccess)
                {
                    logger.LogWarning("Database sync reported: {Error}", result.Error);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Database sync crashed");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
