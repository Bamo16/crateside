using System.Diagnostics.CodeAnalysis;
using Crateside.Core.Imports;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Playlist;
using Crateside.Core.Samples;
using Crateside.Core.WorkLists;
using Microsoft.Extensions.Options;

namespace Crateside.Core.Orchestration.Download;

/// <summary>Fetches one source at a time, for as long as any is owed.</summary>
public sealed class DownloadDrainer(
    LedgerStore store,
    WorkListService queue,
    DownloadRunner runner,
    DownloadSelector selector,
    JobStore jobs,
    WorkingSet workingSet,
    IOptions<CratesidePaths> paths,
    TimeProvider? time = null,
    PremiumSession? premium = null
) : IStageDrainer
{
    private readonly CratesidePaths _paths = paths.Value;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public JobStage Stage => JobStage.Download;

    public async Task<StageTick> DrainOnceAsync(CancellationToken ct = default)
    {
        WorkListsView view;

        try
        {
            view = await queue.ReadAsync(ct);
        }
        catch (PlaylistUnavailableException ex)
        {
            return StageTick.Unavailable(ex.Message);
        }

        return await DrainOnceAsync(view, ct);
    }

    /// <summary>Fetches or copies the next source <paramref name="view"/> owes, if any.</summary>
    internal async Task<StageTick> DrainOnceAsync(WorkListsView view, CancellationToken ct)
    {
        if (!selector.TryPickNext(view, out var wanted))
            return StageTick.Idle;

        var ledger = store.Read();
        var order = WorkOrder.Compose(wanted.Track, ledger);

        jobs.Record(wanted.TrackKey, JobStage.Download, JobStatus.Running);

        var destination = _paths.DestinationFor(order.Destination);

        string? error;
        string? summary;

        if (wanted.Copy)
            (error, summary) = Copied(wanted.TrackKey, destination);
        else
        {
            var result = await runner.RunAsync(
                wanted.Url,
                wanted.Into ?? destination,
                order.Recipe.Format,
                ct,
                asOffered: wanted.IsAdded && TakenAsItComes(wanted)
            );

            // Still owed, with no strike.
            if (result.PausedFor is not null)
            {
                jobs.Record(
                    wanted.TrackKey,
                    JobStage.Download,
                    JobStatus.Held,
                    error: result.Error
                );

                return StageTick.Held(result.Error!);
            }

            if (result.NoPremium is { } status)
                return Parked(wanted, order, status, result.Error!);

            (error, summary) = result.IsSuccess
                ? (Placed(wanted, result), result.Summary)
                : (result.Error, null);
        }

        jobs.Record(
            wanted.TrackKey,
            JobStage.Download,
            error is null ? JobStatus.Succeeded : JobStatus.Failed,
            error: error,
            summary: error is null ? summary : null
        );

        return StageTick.Ran(order, error is null, error);
    }

    /// <summary>Records the upload's shortfall with no file, which parks the track until the user answers.</summary>
    private StageTick Parked(
        WantedDownload wanted,
        WorkOrder order,
        PremiumStatus status,
        string reason
    )
    {
        workingSet.SaveAcquisition(
            wanted.TrackKey,
            new Acquisition { PremiumStatus = status, NothingFetched = true }
        );
        jobs.Record(wanted.TrackKey, JobStage.Download, JobStatus.Held, error: reason);

        return StageTick.Ran(order, true, null);
    }

    /// <summary>
    /// Whether the source is already a sample in Staging or the library. A second copy in the stem
    /// folder makes the next handoff refuse to move anything, guide included.
    /// </summary>
    internal static bool IsFiled(CratesidePaths paths, string fileName) =>
        File.Exists(Path.Combine(paths.StagingFolder, fileName))
        || (
            Directory.Exists(paths.LibraryFolder)
            && Directory
                .EnumerateFiles(paths.LibraryFolder, fileName, SearchOption.AllDirectories)
                .Any()
        );

    /// <summary>
    /// Copies the separation source into the destination, for a plan that keeps it as a sample.
    /// </summary>
    private (string? Error, string? Summary) Copied(string trackKey, string destination)
    {
        if (!workingSet.TryGetSource(trackKey, out var held))
            return ("the audio to copy is no longer on disk", null);

        if (IsFiled(_paths, Path.GetFileName(held)))
            return (null, "kept the source as a sample, which was already filed");

        try
        {
            Directory.CreateDirectory(destination);
            var copy = Path.Combine(destination, Path.GetFileName(held));

            File.Copy(held, copy, overwrite: true);

            if (
                !TrackKeys.IsVideoId(trackKey)
                && !KeptSourceStamp.TryWrite(
                    copy,
                    trackKey,
                    DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime),
                    out var problem
                )
            )
            {
                File.Delete(copy);

                return ($"the kept source could not be stamped: {problem}", null);
            }

            return (null, "kept the source as a sample");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ($"the source could not be copied: {ex.Message}", null);
        }
    }

    /// <summary>
    /// Puts the fetched file where the pipeline expects it, recording its quality against its own
    /// video ID so a poor added source never parks the track (ADR 0019).
    /// </summary>
    private string? Placed(WantedDownload wanted, DownloadResult result)
    {
        workingSet.SaveAcquisition(
            wanted.TrackKey,
            result.Acquisition! with
            {
                IsAccepted =
                    IsAccepted(wanted)
                    || wanted.AsOffered
                    || premium?.Audio is PremiumAudio.NonPremium,
            }
        );

        if (wanted.Label is not { } label)
            return null;

        if (!TrySuffix(result.Path!, label, out var suffixed, out var problem))
            return problem;

        if (wanted.Type is not { } type || SampleTyping.TryWrite(suffixed, type, out var untyped))
            return null;

        // Removed so the retry fetches it again rather than staging it untyped.
        try
        {
            File.Delete(suffixed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return $"downloaded, but could not be marked {type}: {untyped}";
    }

    /// <summary>An added source's answer: given on the add form, or by the file fetched before.</summary>
    private bool TakenAsItComes(WantedDownload wanted) =>
        wanted.AsOffered
        || workingSet.AcquisitionFor(wanted.TrackKey) is { NothingFetched: false } held
            && (held.IsAccepted || held.IsAboutTheSource);

    /// <summary>
    /// Whether the user already took this upload's audio as it comes, before this download of it
    /// landed (#31).
    /// </summary>
    internal static bool IsAccepted(WantedDownload wanted) =>
        wanted is { IsAdded: false }
        && (
            // A site's audio has no Premium format to fall short of.
            !TrackKeys.IsVideoId(wanted.TrackKey)
            || (
                wanted.Track.AcceptedUpload is { } accepted
                && YouTubeUrl.TryGetVideoId(wanted.Url, out var upload)
                && upload.Equals(accepted, StringComparison.Ordinal)
            )
        );

    /// <summary>
    /// Renames a fetched source to carry its label, which the handoff then preserves while it
    /// swaps the track-name half.
    /// </summary>
    private static bool TrySuffix(
        string path,
        string label,
        out string renamed,
        [NotNullWhen(false)] out string? problem
    )
    {
        renamed = StemFileName.Labeled(path, label);

        try
        {
            File.Move(path, renamed, overwrite: true);
            problem = null;

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"downloaded, but could not be named ({label}): {ex.Message}";

            return false;
        }
    }
}
