using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Humanizer;

namespace Crateside.Core.Orchestration.Separation;

/// <summary>
/// Keeps separation single-flight across restarts, adopting a <c>stemforge-cli</c> that outlived
/// one and reading its result off disk once it ends (ADR 0042).
/// </summary>
public sealed class SeparationInterlock(
    JobStore jobs,
    IProcessProbe probe,
    CratesidePaths? paths = null,
    DeletionLog? deletions = null
)
{
    public const string UntickedMidCut = "unticked mid-cut: nothing it was making is still wanted";

    private readonly ConcurrentDictionary<string, string> _stops = new(StringComparer.Ordinal);

    /// <summary>Per track, the preset names its running cut makes and is to drop as they land.</summary>
    private readonly ConcurrentDictionary<string, ImmutableHashSet<string>> _unticked = new(
        StringComparer.Ordinal
    );

    /// <summary>
    /// Unticks a preset under this track's running cut: stops the cut when nothing it is making is
    /// still wanted, else drops that stem as it lands (ADR 0120).
    /// </summary>
    public UntickOutcome Untick(
        string trackKey,
        StemPlan wanted,
        string presetId,
        string? displayName
    )
    {
        if (
            !jobs.TryGet(trackKey, JobStage.Separation, out var job)
            || !job.IsOpen
            || !IsStillRunning(job)
        )
            return UntickOutcome.NotRunning;

        var making = job.Promise?.Presets;

        if (making is not null && !making.Contains(presetId, StringComparer.OrdinalIgnoreCase))
            return UntickOutcome.NotRunning;

        if (
            making is not null
            && !making.Any(preset =>
                wanted.Presets.Contains(preset, StringComparer.OrdinalIgnoreCase)
            )
            && Stop(job)
        )
            return UntickOutcome.Stopped;

        if (displayName is not null)
            _unticked.AddOrUpdate(
                trackKey,
                _ => ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, displayName),
                (_, names) => names.Add(displayName)
            );

        return UntickOutcome.Dropping;
    }

    /// <summary>Ticks a preset back on, so the running cut keeps it after all.</summary>
    public void Retick(string trackKey, string displayName) =>
        _unticked.AddOrUpdate(
            trackKey,
            _ => ImmutableHashSet<string>.Empty.WithComparer(StringComparer.OrdinalIgnoreCase),
            (_, names) => names.Remove(displayName)
        );

    /// <summary>Why this track's cut was stopped, once, for the run that was waiting on it.</summary>
    public string? TakeStop(string trackKey) =>
        _stops.TryRemove(trackKey, out var reason) ? reason : null;

    /// <summary>Recycles the outputs of presets unticked while they were being cut, and answers the rest.</summary>
    public IReadOnlyList<string> DropUnticked(string trackKey, IReadOnlyList<string> outputs)
    {
        if (!_unticked.TryRemove(trackKey, out var names) || names.IsEmpty)
            return outputs;

        var dropped = outputs
            .Where(output => StemTagReader.PresetOf(output) is { } preset && names.Contains(preset))
            .ToArray();

        foreach (var output in dropped)
            Recycle(output, "unticked while it was being cut");

        return [.. outputs.Except(dropped)];
    }

    /// <summary>
    /// Ends the cut and recycles what it wrote. Canceled is recorded before the process ends, so
    /// the drain's settle cannot read the ended run as a failure.
    /// </summary>
    private bool Stop(TrackJob job)
    {
        if (job is not { ProcessId: { } processId, ProcessStartedAt: { } startedAt })
            return false;

        _stops[job.TrackKey] = UntickedMidCut;
        Cancel(job.TrackKey, UntickedMidCut);

        if (!probe.TryStop(processId, startedAt))
        {
            _stops.TryRemove(job.TrackKey, out _);

            // It ended on its own just now: reopened, so it is settled as any ended run is.
            jobs.Record(
                job.TrackKey,
                JobStage.Separation,
                JobStatus.Running,
                processId,
                startedAt,
                promise: job.Promise
            );

            return false;
        }

        if (paths is not null && job.Promise is { } promise)
            foreach (var partial in PartialOutputs(job, paths.DestinationFor(promise.Destination)))
                Recycle(partial, UntickedMidCut);

        return true;
    }

    /// <summary>A file still held is left where it is: an unwanted stem is no reason to fail.</summary>
    private void Recycle(string path, string reason)
    {
        try
        {
            (deletions ?? DeletionLog.None).Recycle(path, reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// What a stopped run left: this track's stems, and files not yet tagged (written under the
    /// separator's own name), from since it started. Only one separation writes at a time.
    /// </summary>
    private static IEnumerable<string> PartialOutputs(TrackJob job, string directory) =>
        Directory.Exists(directory)
            ? Directory
                .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Where(SampleFiles.IsAudio)
                .Where(file =>
                    job.ProcessStartedAt is { } started
                    && File.GetLastWriteTimeUtc(file) >= started.UtcDateTime.AddSeconds(-1)
                )
                .Where(file =>
                    StemTagReader.Read(file)?.Provenance?.SourceTrackKey is not { } key
                    || key == job.TrackKey
                )
                .ToArray()
            : [];

    /// <summary>
    /// Squares the recorded jobs against what is actually running. Call this on startup, before
    /// anything is allowed to launch.
    /// </summary>
    public SeparationReconciliation Reconcile()
    {
        List<TrackJob> adopted = [];
        List<TrackJob> unlaunched = [];

        foreach (var job in jobs.Open(JobStage.Separation).Where(job => job.ProcessId is null))
            unlaunched.Add(
                jobs.Record(
                    job.TrackKey,
                    JobStage.Separation,
                    JobStatus.Failed,
                    error: "separation was interrupted before it started"
                )
            );

        foreach (var job in jobs.Open(JobStage.Separation).Where(IsStillRunning))
            adopted.Add(
                jobs.Record(
                    job.TrackKey,
                    JobStage.Separation,
                    JobStatus.Running,
                    job.ProcessId,
                    job.ProcessStartedAt,
                    adopted: true
                )
            );

        var settled = SettleEnded();

        return settled with
        {
            Adopted = adopted,
            Abandoned = [.. unlaunched, .. settled.Abandoned],
        };
    }

    /// <summary>
    /// Records how every launched separation whose process has ended turned out, reading what it
    /// wrote off disk, since nobody was left to read its output.
    /// </summary>
    public SeparationReconciliation SettleEnded()
    {
        List<SettledSeparation> finished = [];
        List<TrackJob> abandoned = [];

        foreach (
            var job in jobs.Open(JobStage.Separation)
                .Where(job => job.ProcessId is not null && !IsStillRunning(job))
        )
        {
            if (Settle(job) is { } settled)
                finished.Add(settled);
            else if (jobs.TryGet(job.TrackKey, JobStage.Separation, out var failed))
                abandoned.Add(failed);
        }

        return new SeparationReconciliation
        {
            Adopted = [],
            Finished = finished,
            Abandoned = abandoned,
        };
    }

    /// <summary>The separation happening right now, if there is one — the gate every launch must pass through.</summary>
    public bool TryGetLive([NotNullWhen(true)] out TrackJob? job)
    {
        job = jobs.Open(JobStage.Separation).FirstOrDefault(IsStillRunning);

        return job is not null;
    }

    /// <summary>
    /// Whether this track's separation process is alive right now, and so may still be writing
    /// files; a recorded <c>Running</c> whose process is gone says nothing.
    /// </summary>
    public bool IsSeparating(string trackKey) =>
        jobs.TryGet(trackKey, JobStage.Separation, out var job)
        && job.IsOpen
        && IsStillRunning(job);

    /// <summary>Records that a separation process has been launched and now owns the GPU.</summary>
    public TrackJob Claim(
        string trackKey,
        int processId,
        DateTimeOffset processStartedAt,
        SeparationPromise? promise = null
    ) =>
        jobs.Record(
            trackKey,
            JobStage.Separation,
            JobStatus.Running,
            processId,
            processStartedAt,
            promise: promise
        );

    /// <summary>Records how a separation ended, freeing the GPU for the next one.</summary>
    public TrackJob Release(string trackKey, string? error = null, string? summary = null) =>
        jobs.Record(
            trackKey,
            JobStage.Separation,
            error is null ? JobStatus.Succeeded : JobStatus.Failed,
            error: error,
            summary: error is null ? summary : null
        );

    /// <summary>Records a separation as canceled, which leaves the track owed a run rather than failed.</summary>
    public TrackJob Cancel(string trackKey, string reason) =>
        jobs.Record(trackKey, JobStage.Separation, JobStatus.Canceled, error: reason);

    /// <summary>The separation, recorded as succeeded, or null once it is recorded as failed.</summary>
    private SettledSeparation? Settle(TrackJob job)
    {
        if (job is not { ProcessId: { } processId, Promise: { } promise } || paths is null)
        {
            // Launched before crateside recorded what a run promised.
            jobs.Record(
                job.TrackKey,
                JobStage.Separation,
                JobStatus.Failed,
                error: $"separation process {job.ProcessId} is gone without recording a result"
            );

            return null;
        }

        var outputs = WrittenSince(job, paths.DestinationFor(promise.Destination));

        if (outputs.Count < promise.ExpectedOutputs)
        {
            jobs.Record(
                job.TrackKey,
                JobStage.Separation,
                JobStatus.Failed,
                error: $"separation process {processId} ended having written "
                    + $"{"file".ToQuantity(outputs.Count)} of the {promise.ExpectedOutputs} it was launched for"
            );

            return null;
        }

        return new SettledSeparation(
            Release(
                job.TrackKey,
                summary: $"{"file".ToQuantity(outputs.Count)} written while crateside was not watching"
            ),
            promise,
            DropUnticked(job.TrackKey, outputs)
        );
    }

    private static IReadOnlyList<string> WrittenSince(TrackJob job, string directory) =>
        [
            .. StemTagReader
                .FilesCutFrom(directory, job.TrackKey)
                // A stem from an earlier run of the same track is not this run's output.
                .Where(file =>
                    job.ProcessStartedAt is not { } started
                    || File.GetLastWriteTimeUtc(file) >= started.UtcDateTime.AddSeconds(-1)
                ),
        ];

    private bool IsStillRunning(TrackJob job)
    {
        // Queued but never launched: no process was ever started, so nothing is running.
        if (job.ProcessId is not { } processId)
            return false;

        if (!probe.TryGetStartTime(processId, out var startedAt))
            return false;

        // Unverifiable PID is treated as running: a wrong adopt costs a delay, a wrong launch
        // double-books the GPU.
        if (job.ProcessStartedAt is not { } recorded)
            return true;

        // Whole seconds, because the value has been through JSON since it was measured.
        return Math.Abs((startedAt - recorded).TotalSeconds) < 1;
    }
}

/// <summary>What a reconciliation found: which separations were still going, and how the rest ended.</summary>
public sealed record SeparationReconciliation
{
    /// <summary>Still running, and now being watched again by this crateside.</summary>
    public required IReadOnlyList<TrackJob> Adopted { get; init; }

    /// <summary>Ended with everything it was launched for on disk; recorded as succeeded.</summary>
    public required IReadOnlyList<SettledSeparation> Finished { get; init; }

    /// <summary>Ended short, or with no record of what it was for; marked failed and eligible to be retried.</summary>
    public required IReadOnlyList<TrackJob> Abandoned { get; init; }

    public bool FoundAnything => Adopted.Count > 0 || Finished.Count > 0 || Abandoned.Count > 0;
}

/// <summary>What unticking a preset did to the track's running cut.</summary>
public enum UntickOutcome
{
    /// <summary>No cut of this track is making that preset, so the plan change is all there is.</summary>
    NotRunning,

    /// <summary>The cut was making nothing else still wanted, so it was stopped and what it wrote recycled.</summary>
    Stopped,

    /// <summary>The cut goes on for the presets still wanted, and the unticked stem is recycled as it lands.</summary>
    Dropping,
}

/// <summary>A separation that ended while nobody was reading its output, and the stems it wrote.</summary>
public sealed record SettledSeparation(
    TrackJob Job,
    SeparationPromise Promise,
    IReadOnlyList<string> OutputFiles
);
