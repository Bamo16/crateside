using AbleKit.Analysis;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;

namespace Crateside.Api;

public interface IClipStartTrueUps
{
    /// <summary>True up every library track whose default clip starts off a bar line; a dry run lists what it would change and writes nothing.</summary>
    Task<ClipStartTrueUpReport> RunAsync(
        IEnumerable<TrackRow> rows,
        bool dryRun,
        CancellationToken ct
    );
}

/// <summary>
/// Puts each flagged library track's clip start on a bar line through the warp view's Save (ADR 0129): every
/// stem of the track together, each sidecar backed up first, the save recorded as any warp save is.
/// </summary>
public sealed class ClipStartTrueUps(RowWarpPlans plans, ITrackWarpRequests warps)
    : IClipStartTrueUps
{
    public async Task<ClipStartTrueUpReport> RunAsync(
        IEnumerable<TrackRow> rows,
        bool dryRun,
        CancellationToken ct
    )
    {
        var (eligible, inStaging) = ClipStartTrueUp.Select(rows);
        List<TrackTrueUp> tracks = [];

        foreach (var row in eligible)
        {
            ct.ThrowIfCancellationRequested();
            tracks.Add(await TrueUpAsync(row, dryRun, ct));
        }

        tracks.AddRange(
            inStaging.Select(row => new TrackTrueUp
            {
                TrackKey = row.TrackKey,
                Title = row.Title,
                Outcome = "Skipped",
                Why = "Still in Staging, so unfinished.",
            })
        );

        return new ClipStartTrueUpReport
        {
            DryRun = dryRun,
            Changed = tracks.Count(track => track.Outcome is "Changed"),
            WouldChange = tracks.Count(track => track.Outcome is "WouldChange"),
            Tracks = tracks,
        };
    }

    private async Task<TrackTrueUp> TrueUpAsync(TrackRow row, bool dryRun, CancellationToken ct)
    {
        ClipStartShift? shift;

        try
        {
            shift = plans.GroupOf(row).Group.Lender?.Sidecar is { } sidecar
                ? ClipStartTrueUp.Of(sidecar)
                : null;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Of(row, "Refused", ex.Message);
        }

        if (shift is null)
            return Of(row, "Skipped", "No warp of the track's own starts its clip off a bar line.");

        var report = Of(row, dryRun ? "WouldChange" : "Changed", null) with
        {
            FromBeat = shift.From,
            ToBeat = shift.To,
            Delta = shift.Delta,
            ToBar = shift.Bar,
        };

        if (dryRun)
            return report;

        var outcome = await warps.ApplyDraftAsync(row, _ => shift.Draft, ct);

        return outcome switch
        {
            WarpApiOutcome.Saved(var saved) => report with
            {
                Save = saved.Save,
                Stems = [.. saved.Stems],
            },
            WarpApiOutcome.Refused refused => report with
            {
                Outcome = "Refused",
                Why = $"{refused.Outcome}: {refused.Why}",
            },
            _ => report with { Outcome = "Refused", Why = "Unexpected outcome." },
        };
    }

    private static TrackTrueUp Of(TrackRow row, string outcome, string? why) =>
        new()
        {
            TrackKey = row.TrackKey,
            Title = row.Title,
            Outcome = outcome,
            Why = why,
        };
}

/// <summary>What a bulk clip-start true-up changed, or with <c>dryRun</c> would.</summary>
public sealed record ClipStartTrueUpReport
{
    public required bool DryRun { get; init; }

    /// <summary>Tracks written.</summary>
    public required int Changed { get; init; }

    /// <summary>On a dry run, tracks that a real one would write.</summary>
    public required int WouldChange { get; init; }

    public required IReadOnlyList<TrackTrueUp> Tracks { get; init; }
}

/// <summary>One track in a true-up: the clip start's beat before and after, and how far every beat number moved.</summary>
public sealed record TrackTrueUp
{
    public required string TrackKey { get; init; }

    public required string Title { get; init; }

    /// <summary>WouldChange, Changed, Skipped (still in Staging, or nothing to move) or Refused (nothing was written).</summary>
    public required string Outcome { get; init; }

    public string? Why { get; init; }

    public double? FromBeat { get; init; }

    public double? ToBeat { get; init; }

    /// <summary>Beats added to every marker and clip beat; the audio does not move.</summary>
    public double? Delta { get; init; }

    /// <summary>The bar of Live's ruler the clip now starts on.</summary>
    public int? ToBar { get; init; }

    /// <summary>Names the save for <c>POST /api/tracks/{trackKey}/warp/undo</c>, until the app restarts.</summary>
    public string? Save { get; init; }

    public IReadOnlyList<string>? Stems { get; init; }
}
