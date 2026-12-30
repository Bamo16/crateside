using Crateside.Core.Orchestration.Download;

namespace Crateside;

/// <summary>Fetches and replaces for the tracks the user asked to bring up to Premium; the cuts are the drain loop's.</summary>
public sealed class PremiumUpgradeWorker(
    PremiumUpgrade upgrades,
    ILogger<PremiumUpgradeWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var more = false;

                try
                {
                    more = await upgrades.AdvanceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Bringing a track up to Premium failed");
                }

                if (!more)
                    await upgrades.Work.WaitForWorkAsync(IdleDelay, stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }
}
