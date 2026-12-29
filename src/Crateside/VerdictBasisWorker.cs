using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Watching;

namespace Crateside;

/// <summary>
/// Keeps what a basis is calculated from (ADR 0119): reads the pages looked up again into the ledger,
/// fetches the contributors of each cited TheoryTab once, and records which verdicts' keys the stems carry.
/// </summary>
public sealed class VerdictBasisWorker(
    PageFacts facts,
    TaggedVerdicts tagged,
    FileChanges changes,
    ILogger<VerdictBasisWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        var listener = changes.Listen();

        // Before anything can change a basis: what the stems carry now was tagged under it.
        tagged.Mark();

        try
        {
            if (facts.ImportRefreshed() is > 0 and var imported)
                logger.LogInformation("Read the pages of {Count} tracks into the ledger", imported);

            var contributors = await facts.FetchContributorsAsync(stoppingToken);

            logger.LogInformation("Fetched contributors: {Outcome}", contributors);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The pages behind the verdict bases could not be read");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await listener.WaitAsync(Refresh, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            tagged.Mark();
        }
    }
}
