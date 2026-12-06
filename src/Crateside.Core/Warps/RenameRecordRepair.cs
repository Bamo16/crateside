using AbleKit.Analysis;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Samples;

namespace Crateside.Core.Warps;

/// <summary>
/// Gives back the written-warp record a rename used to drop: a sidecar crateside made on a staged
/// stem whose track was renamed, which then read as the user's own (ADR 0122). Runs once.
/// </summary>
public sealed class RenameRecordRepair(
    CratesidePaths paths,
    ActionLog actions,
    WrittenWarps written
)
{
    /// <summary>How long after a stem landed its auto warp may have been written.</summary>
    internal static readonly TimeSpan AutoWarpWindow = TimeSpan.FromMinutes(5);

    /// <summary>The track a stem was cut from, read from its tags.</summary>
    internal Func<string, string?> TrackOf { get; init; } =
        audio => StemTagReader.Read(audio)?.SourceTrackKey;

    public bool HasRun => File.Exists(paths.RenameRecordRepairFile);

    /// <summary>The stems given a record, and the stems left as the user's.</summary>
    public (IReadOnlyList<string> Recorded, IReadOnlyList<string> Left) Run()
    {
        var renamed = actions
            .All()
            .Where(action => action.Kind is UserActionKind.Renamed)
            .GroupBy(action => action.TrackKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Min(action => action.At));

        List<string> recorded = [];
        List<string> left = [];

        if (renamed.Count > 0 && Directory.Exists(paths.StagingFolder))
        {
            foreach (
                var audio in Directory
                    .EnumerateFiles(paths.StagingFolder, "*", SearchOption.TopDirectoryOnly)
                    .Where(SampleFiles.IsAudio)
            )
            {
                if (
                    written.Ever(audio) is not null
                    || TrackOf(audio) is not { } key
                    || !renamed.TryGetValue(key, out var renamedAt)
                    || !AnalysisFile.TryRead(StemFileName.AnalysisFor(audio), out var sidecar)
                    || !sidecar.IsDefaultClipSaved
                )
                    continue;

                var sidecarAt = File.GetLastWriteTimeUtc(StemFileName.AnalysisFor(audio));

                if (IsWarpOff(sidecar))
                {
                    written.RecordUnwarped(audio);
                    recorded.Add(audio);
                }
                else if (
                    sidecar.Warp.IsWarped
                    && sidecarAt < renamedAt.UtcDateTime
                    && sidecarAt - File.GetCreationTimeUtc(audio) is var after
                    && after >= TimeSpan.FromSeconds(-5)
                    && after <= AutoWarpWindow
                )
                {
                    written.RecordAutoWarp(audio);
                    recorded.Add(audio);
                }
                else
                {
                    left.Add(audio);
                }
            }
        }

        File.WriteAllText(paths.RenameRecordRepairFile, DateTime.UtcNow.ToString("O"));

        return (recorded, left);
    }

    /// <summary>A clip with Warp off and the marker pair at 0 s that crateside writes.</summary>
    private static bool IsWarpOff(AnalysisFile sidecar) =>
        sidecar.Warp is { IsWarped: false, Markers: [{ Seconds: 0 }, _] };
}
