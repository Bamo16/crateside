using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;

namespace Crateside;

/// <summary>
/// The one-off behind brief 31 (ADR 0119): reads the pages looked up again into the ledger, fetches the
/// contributors of each cited TheoryTab once, and keeps the review list of the verdicts below the tag
/// line beside the ledger until the maintainer has seen it. Detector readings come from the evidence stage's backfill.
/// </summary>
public sealed class BasisSwitchOverWorker(
    PageFacts facts,
    LedgerStore ledger,
    CratesidePaths paths,
    ILogger<BasisSwitchOverWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan Start = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(Start, stoppingToken);

            if (facts.ImportRefreshed() is > 0 and var imported)
                logger.LogInformation("Read the pages of {Count} tracks into the ledger", imported);

            var contributors = await facts.FetchContributorsAsync(stoppingToken);

            logger.LogInformation("Fetched contributors: {Outcome}", contributors);

            while (!stoppingToken.IsCancellationRequested)
            {
                WriteList();
                await Task.Delay(Refresh, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The review list for the verdict basis could not be kept");
        }
    }

    private void WriteList()
    {
        var held = BasisReviewList.Held(ledger.Read());

        if (held.Count is 0)
            return;

        File.WriteAllText(paths.BasisReviewListFile, BasisReviewList.Markdown(held));
    }
}
