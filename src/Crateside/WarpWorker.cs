using System.Diagnostics;
using Crateside.Core.Ableton;
using Crateside.Core.Staging;
using Crateside.Core.Warps;
using Crateside.Core.Watching;
using Humanizer;
using Microsoft.Extensions.Options;

namespace Crateside;

/// <summary>
/// Lends staged stems their siblings' finished warps, or writes auto warps, and marks each stem's
/// state in Live (#130), when Staging or the library changes and every ten minutes besides.
/// Decoding runs on the CPU and contends for nothing, so this runs unattended like detection
/// (ADR 0043, ADR 0047).
/// </summary>
public sealed class WarpWorker(
    WarpLending lending,
    WarpActions actions,
    DrumCutWarps drumCuts,
    StagingMarks marks,
    KeptStemMarks keptMarks,
    FileChanges changes,
    IOptions<WarpOptions> options,
    ILogger<WarpWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly FileChanges.Listener _wake = changes.Listen();
    private readonly FileChanges.Listener _cutWake = changes.Listen();

    // The cuts have a loop of their own: one is dragged into Live within minutes of a start, and the
    // first pass of lending can take as long.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(
            Task.Run(() => WarpCutsAsync(stoppingToken), CancellationToken.None),
            Task.Run(() => LendAsync(stoppingToken), CancellationToken.None)
        );

    private async Task WarpCutsAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var cut in drumCuts.WarpNew())
                    Log(cut);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Warping drum cuts failed");
            }

            try
            {
                await _cutWake.WaitAsync(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task LendAsync(CancellationToken stoppingToken)
    {
        var lends = options.Value is not { LendAutomatically: false, AutoWarps: AutoWarps.Off };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var putBack in actions.PutBack())
                    logger.LogInformation(
                        "Put the warp back into Live's fresh analysis of {Target}",
                        Path.GetFileName(putBack)
                    );

                if (lends)
                {
                    foreach (var loan in await lending.LendAsync(stoppingToken))
                        Log(loan);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Lending warps failed");
            }

            try
            {
                Mark();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Marking staged stems in Live failed");
            }

            try
            {
                await _wake.WaitAsync(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Mark()
    {
        foreach (var recolored in marks.Recolor())
            logger.LogInformation("Gave {Target} its clip color", Path.GetFileName(recolored));

        Report(marks.Collect(), "staged file");
        Report(keptMarks.Collect(), "kept warp guide");
    }

    private void Report(TagWriteOutcome outcome, string what)
    {
        switch (outcome)
        {
            case TagWriteOutcome.Written(0):
                break;

            case TagWriteOutcome.Written(var moved):
                logger.LogInformation(
                    "Moved {Moved} between Live's Collections",
                    what.ToQuantity(moved)
                );

                break;

            // Another write got to the store first; the next change or the timer tries again.
            case TagWriteOutcome.Stale:
                break;

            case TagWriteOutcome.Rejected(var error):
                logger.LogWarning("Could not put {What}s in Collections: {Error}", what, error);

                break;

            default:
                throw new UnreachableException();
        }
    }

    private void Log(DrumCutResult cut)
    {
        var name = Path.GetFileName(cut.Path);

        switch (cut.Outcome)
        {
            case DrumCutOutcome.Warped(var from, _):
                logger.LogInformation(
                    "Warped the drum cut {Cut} with the warp of {From}",
                    name,
                    Path.GetFileName(from)
                );

                break;

            case DrumCutOutcome.Left(var why):
                logger.LogInformation("Left the drum cut {Cut} alone: {Why}", name, why);

                break;
        }
    }

    private void Log(WarpLoan loan)
    {
        var target = Path.GetFileName(loan.Target);

        switch (loan.Outcome)
        {
            case WarpOutcome.Written(var from, var transientsFrom):
                logger.LogInformation(
                    "Warped {Target} with the warp of {From}, transients {Transients}",
                    target,
                    Path.GetFileName(from),
                    Transients(transientsFrom)
                );

                break;

            case WarpOutcome.Started(var bpm, var transientsFrom, _):
                logger.LogInformation(
                    "Gave {Target} an auto warp at {Bpm} BPM, transients {Transients}",
                    target,
                    bpm,
                    Transients(transientsFrom)
                );

                break;

            case WarpOutcome.Unwarped(var transientsFrom, _):
                logger.LogInformation(
                    "Gave {Target} a clip with Warp off at its gain, transients {Transients}",
                    target,
                    Transients(transientsFrom)
                );

                break;

            case WarpOutcome.SiblingsDisagree(var siblings):
                logger.LogWarning(
                    "Not warping {Target}: the stems it could take a warp from hold different ones ({Siblings})",
                    target,
                    string.Join(", ", siblings.Select(Path.GetFileName))
                );

                break;

            case WarpOutcome.LengthsDiffer(var sibling, var siblingFrames, var targetFrames):
                logger.LogWarning(
                    "Not warping {Target}: {TargetFrames} frames long, but {Sibling} is {SiblingFrames}",
                    target,
                    targetFrames,
                    Path.GetFileName(sibling),
                    siblingFrames
                );

                break;

            // Filed or deleted while the pass was reading it: nothing is left to warp.
            case WarpOutcome.Failed when !File.Exists(loan.Target):
                logger.LogDebug("{Target} left staging before it could be warped", target);

                break;

            case WarpOutcome.Failed(var error):
                logger.LogWarning("Could not warp {Target}: {Error}", target, error);

                break;
        }
    }

    private static string Transients(string? from) =>
        from is null
            ? "detected by crateside"
            : $"from Live's analysis of {Path.GetFileName(from)}";
}
