using Crateside.Core.Warps;

namespace Crateside;

/// <summary>
/// Gives the stems a rename once cost their written-warp record that record again, once after start
/// (ADR 0122).
/// </summary>
public sealed class RenameRecordRepairWorker(
    RenameRecordRepair repair,
    ILogger<RenameRecordRepairWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (repair.HasRun)
            return;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);

            var (recorded, left) = repair.Run();

            foreach (var path in recorded)
                logger.LogInformation(
                    "Restored the written-warp record a rename dropped for {Sample}",
                    path
                );

            logger.LogInformation(
                "Rename record repair: {Recorded} restored; {Left} left as the user's: {Samples}",
                recorded.Count,
                left.Count,
                string.Join("; ", left.Select(Path.GetFileName))
            );
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Repairing warp records lost to renames failed; trying at next start"
            );
        }
    }
}
