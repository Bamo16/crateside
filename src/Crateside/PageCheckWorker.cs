using Crateside.Core.Orchestration.Verdict;

namespace Crateside;

/// <summary>Checks the counted TheoryTabs that are due, and waits a day after a refusal (ADR 0132).</summary>
public sealed class PageCheckWorker(PageChecks checks, ILogger<PageCheckWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan FirstLook = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Look = TimeSpan.FromHours(1);
    private static readonly TimeSpan AfterRefusal = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var wait = FirstLook;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(wait, stoppingToken);
                wait = Look;

                if (checks.Due() is not { Count: > 0 } due)
                    continue;

                var outcome = await checks.CheckAsync(due, stoppingToken);

                logger.LogInformation("Checked pages for edits: {Outcome}", outcome);

                if (outcome is PageCheckOutcome.Stopped)
                    wait = AfterRefusal;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Pages could not be checked for edits");
            }
        }
    }
}
