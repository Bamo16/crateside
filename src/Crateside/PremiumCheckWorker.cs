using Crateside.Core.Orchestration.Download;

namespace Crateside;

/// <summary>Checks the session at startup and every quarter hour for as long as downloads are paused.</summary>
public sealed class PremiumCheckWorker(PremiumSession premium, ILogger<PremiumCheckWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var atStartup = true;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var was = premium.Pause;
                    var now = atStartup
                        ? await premium.CheckAsync(stoppingToken)
                        : await premium.CheckIfDueAsync(stoppingToken);

                    if (was is not null && now is null)
                        logger.LogInformation("The YouTube session is Premium; downloads resume");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The session check failed");
                }

                atStartup = false;
                await Task.Delay(Tick, stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }
}
