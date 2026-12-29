using Crateside.Core.Ledger;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Samples;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Humanizer;
using Microsoft.Extensions.Options;

namespace Crateside.Core.Orchestration.Handoff;

/// <summary>
/// Works down the stems waiting to be handed to the human half, one track at a time.
/// </summary>
public sealed class HandoffDrainer(
    LedgerStore store,
    HandoffRunner runner,
    HandoffSelector selector,
    JobStore jobs,
    IOptions<CratesidePaths> paths,
    TrackInstructionStore instructions,
    ResolvedNameStore names,
    DeletionLog? deletions = null,
    HandoffSidecars? sidecars = null,
    KeptWarps? keptWarps = null,
    LibraryHandoff? libraryHandoff = null,
    SwapCarryStore? swapCarries = null
) : IStageDrainer
{
    private readonly CratesidePaths _paths = paths.Value;

    public JobStage Stage => JobStage.Handoff;

    public async Task<StageTick> DrainOnceAsync(CancellationToken ct = default)
    {
        var ledger = store.Read();

        StemLanding.ReleaseParked(_paths, ledger, jobs, deletions);

        if (!selector.TryPickNext(out var trackKey, out var stems))
            return StageTick.Idle;

        var subject = ledger.TryGetLatestByTrackKey(trackKey, out var run) ? run.Song : trackKey;

        jobs.Record(trackKey, JobStage.Handoff, JobStatus.Running);

        HandoffResult result;

        try
        {
            // Worked out before the move, so each stem lands in staging with its sidecar (#77).
            var prepared = sidecars is null
                ? new Dictionary<string, PreparedSidecar>()
                : await sidecars.PrepareAsync(stems, ct);

            result = runner.Run(
                stems,
                NameFor(trackKey),
                SupersededStems.In(_paths.StagingFolder, trackKey, ledger, Kept()),
                (from, to) => sidecars?.Moved(prepared, from, to),
                libraryHandoff?.FolderFor(trackKey, prepared, IsOwnSource(trackKey)),
                AddedLabel(trackKey)
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left Running, the job would hold the track out of the queue until a restart.
            result = HandoffResult.Failed(ex.Message);
        }

        if (result.IsSuccess)
        {
            // A swap's first handoff can be a stem that needed no separation; the kept warp and the
            // carried clip start are still owed to the stems the new separation makes (#268).
            if (keptWarps?.KeptAt(trackKey) is { } kept && SeparationSettledSince(trackKey, kept))
                keptWarps.Clear(trackKey);

            if (
                swapCarries?.Of(trackKey) is { } carried
                && SeparationSettledSince(trackKey, carried.At)
            )
                swapCarries.Settled(trackKey);
        }

        jobs.Record(
            trackKey,
            JobStage.Handoff,
            result.IsSuccess ? JobStatus.Succeeded : JobStatus.Failed,
            error: result.Error,
            facts: result.IsSuccess ? new HandoffFacts(result.Moved, result.Cleared) : null
        );

        return StageTick.Ran(subject, result.IsSuccess, result.Error, Cleared(result.Cleared));
    }

    /// <summary>
    /// Whether the track's separation has ended since <paramref name="since"/>, so no stem it owes is
    /// still to come. A separation that ended before the swap belongs to the old upload.
    /// </summary>
    private bool SeparationSettledSince(string trackKey, DateTimeOffset since) =>
        !jobs.TryGet(CutFor(trackKey), JobStage.Separation, out var separation)
        || (separation is { IsOpen: false } && separation.UpdatedAt >= since);

    /// <summary>
    /// The key the jobs that cut an upload's stems are recorded under: the swapped track's own, where
    /// the stems are tagged with the upload it was swapped to (#268).
    /// </summary>
    private string CutFor(string uploadKey) =>
        instructions
            .Read()
            .FirstOrDefault(track =>
                track.TrackKey != uploadKey
                && instructions.CutFromKeys(track.TrackKey).Contains(uploadKey)
            )
            ?.TrackKey
        ?? uploadKey;

    /// <summary>
    /// Said out loud because crateside deleted the user's audio to make room, and the only other
    /// sign of it is samples quietly ceasing to appear in the row (ADR 0014).
    /// </summary>
    private static string? Cleared(int count) =>
        count is 0 ? null : $"{"superseded file".ToQuantity(count)} removed from Staging";

    /// <summary>Every upload the user has asked to keep, across all tracks, and so never superseded.</summary>
    private HashSet<string> Kept() =>
        instructions
            .Read()
            .SelectMany(track => track.Plan?.AddedSources ?? [])
            .Select(source => source.TrackKey)
            .ToHashSet(StringComparer.Ordinal);

    private string? NameFor(string trackKey) => NameFor(trackKey, Owner(trackKey), names.Read());

    /// <summary>
    /// What the user calls the track this file belongs to — through its owner, for an added
    /// source — else, for audio crateside holds, the name its tags gave it (ADR 0014, ADR 0077).
    /// </summary>
    internal static string? NameFor(
        string trackKey,
        TrackInstruction? owner,
        IReadOnlyDictionary<string, ResolvedName> names
    ) =>
        (owner, TrackKeys.IsVideoId(trackKey)) switch
        {
            ({ Name: { Length: > 0 } stated }, _) => stated,
            // A YouTube track's own download already arrives under the name the separator was asked for.
            ({ TrackKey: var key }, true) when key.Equals(trackKey, StringComparison.Ordinal) =>
                null,
            ({ TrackKey: var key }, _) when !key.Equals(trackKey, StringComparison.Ordinal) => names
                .GetValueOrDefault(key)
                ?.BaseName,
            (_, false) => names.GetValueOrDefault(trackKey)?.DisplayTitle is { Length: > 0 } tagged
                ? StemFileName.FileSafe(tagged)
                : null,
            _ => null,
        };

    /// <summary>The label of the added source this upload is, or null for a track's own audio.</summary>
    private string? AddedLabel(string trackKey) =>
        Owner(trackKey)
            ?.Plan?.AddedSources.FirstOrDefault(source =>
                source.TrackKey.Equals(trackKey, StringComparison.Ordinal)
            )
            ?.Label;

    /// <summary>The upload is the track's own, not a source added to a track.</summary>
    private bool IsOwnSource(string trackKey) =>
        Owner(trackKey)?.TrackKey.Equals(trackKey, StringComparison.Ordinal) is true;

    private TrackInstruction? Owner(string trackKey) =>
        instructions
            .Read()
            .FirstOrDefault(track =>
                track.TrackKey.Equals(trackKey, StringComparison.Ordinal)
                || track.Plan?.AddedSources.Any(source =>
                    source.TrackKey.Equals(trackKey, StringComparison.Ordinal)
                )
                    is true
            );
}
