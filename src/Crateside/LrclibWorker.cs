using Crateside.Core.Lrclib;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;

namespace Crateside;

/// <summary>
/// Asks LRCLIB about every track separation is waiting on, one at a time, as soon as a scan lists
/// it (#184, ADR 0117). Never paused: it contends for nothing.
/// </summary>
public sealed class LrclibWorker(
    WorkListService queue,
    LrclibAsker asker,
    TracksService tracks,
    StageSignals signals,
    ILogger<LrclibWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromMinutes(10);

    /// <summary>Between tries when LRCLIB could not be reached; three of them settle a track.</summary>
    private static readonly TimeSpan AfterNoAnswer = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();
    private QueueScan? _latest;
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        queue.Scanned += OnScanned;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                bool reached;

                try
                {
                    reached = await TickAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Asking LRCLIB failed; trying again later");

                    reached = false;
                }

                // A scan comes with every drain tick, so after a failure only the clock wakes it.
                if (reached)
                    await WaitForScanAsync(stoppingToken);
                else
                    await Task.Delay(AfterNoAnswer, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            queue.Scanned -= OnScanned;
        }
    }

    /// <summary>Asks about everything the latest scan owes; false when LRCLIB could not be reached for some.</summary>
    private async Task<bool> TickAsync(CancellationToken ct)
    {
        QueueScan? scan;

        lock (_gate)
            (scan, _latest) = (_latest, null);

        // Every drain tick scans, so there is no need for a scan of its own.
        if (scan is null)
            return true;

        var reached = true;
        var instrumental = 0;

        foreach (var ask in scan.LrclibAsks)
        {
            var record = await asker.AskAsync(ask, ct);

            reached &= record.Answer is not LrclibAnswer.NoAnswer;

            if (record.ChangedPlan)
                instrumental++;

            logger.LogInformation(
                "LRCLIB on {TrackKey} ({Artist} - {Title}): {Answer}",
                ask.TrackKey,
                ask.Artist,
                ask.Title,
                record.Answer
            );

            await Task.Delay(LrclibLookup.Pace, ct);
        }

        if (scan.LrclibAsks.Count > 0)
        {
            signals.Wake(JobStage.Separation);

            if (instrumental > 0)
                await tracks.RefreshAsync(ct);
        }

        return reached;
    }

    private async Task WaitForScanAsync(CancellationToken ct)
    {
        Task wake;

        lock (_gate)
            wake = _wake.Task;

        await Task.WhenAny(Task.Delay(IdleDelay, ct), wake);
        ct.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_wake.Task.IsCompleted)
                _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Wakes only for a scan that owes an ask, so the drainer's ticks cost nothing here.</summary>
    private void OnScanned(QueueScan scan)
    {
        if (scan.LrclibAsks.Count is 0)
            return;

        lock (_gate)
        {
            _latest = scan;
            _wake.TrySetResult();
        }
    }
}
