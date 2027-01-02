using Crateside.Core.Orchestration.Download;
using Crateside.Core.Playlist;
using Crateside.Core.Tracks;

namespace Crateside;

/// <summary>Does the slow reads the pages draw from once at start, so the first page opened has them.</summary>
public sealed class PageReadingsWorker(
    TracksService tracks,
    IDashboardReader dashboard,
    IPremiumUpgrades upgrades,
    PlaylistAuthorizer authorizer,
    ILogger<PageReadingsWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Beside the rest: it waits on YouTube, not the disk. A failed read gives null, and Settings asks again.
        var channel = authorizer.GetAuthorizedChannelAsync(stoppingToken);

        // One after another: each walks the library, and they would only slow one another down.
        try
        {
            await tracks.RefreshAsync(stoppingToken);
            await dashboard.ReadAsync().WaitAsync(stoppingToken);
            await Task.Run(upgrades.Read, stoppingToken);
            await channel;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "A first read for the pages failed; a page will read it again");
        }
    }
}
