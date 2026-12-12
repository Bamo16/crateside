using Crateside.Core.Marks;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Tempo;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;

namespace Crateside.Api;

public interface IMeasuringExclusionRequests
{
    MeasuringOutcome Add(TrackRow row, MeasuringExclusionRequest request);

    MeasuringOutcome Remove(TrackRow row, MeasuringExclusionRequest request);
}

/// <summary>
/// Marks a track, or a stretch of it, as not fit for measuring, or lifts the mark, for the API,
/// through the store the track page's strip uses (ADR 0085), and records who asked.
/// </summary>
public sealed class MeasuringExclusionRequests(
    MeasuringExclusionStore store,
    MeasuringExclusionsReader reader,
    StemWarpReader warps,
    ActionLog actions
) : IMeasuringExclusionRequests
{
    private const string Label = "Not fit for measuring";
    private const double SameStretch = 0.5;

    public MeasuringOutcome Add(TrackRow row, MeasuringExclusionRequest request)
    {
        if (Asker(request) is not { } by)
            return NoOne;

        if (request.Reason?.Trim() is not { Length: > 0 } reason)
            return Bad("reason is required: harness reports quote it");

        if (request.WholeTrack is true)
            store.MarkWholeTrack(row.Song, reason);
        else if (Stretch(row, request, reason, out var stretch) is { } problem)
            return Bad(problem);
        else if (store.Of(row.Song)?.Stretches.Contains(stretch!) is not true)
            store.AddStretch(row.Song, stretch!);
        else
            return new MeasuringOutcome.Changed(reader.Of(row));

        actions.Record(row.TrackKey, UserActionKind.MarkSet, Label, by: by);

        return new MeasuringOutcome.Changed(reader.Of(row));
    }

    public MeasuringOutcome Remove(TrackRow row, MeasuringExclusionRequest request)
    {
        if (Asker(request) is not { } by)
            return NoOne;

        var held = store.Of(row.Song);

        if (request.Range is null && request.StartSeconds is null && request.EndSeconds is null)
        {
            if (held is not null)
            {
                store.Clear(row.Song);
                actions.Record(row.TrackKey, UserActionKind.MarkCleared, Label, by: by);
            }

            return new MeasuringOutcome.Changed(reader.Of(row));
        }

        var found = held?.Stretches.FirstOrDefault(each => Matches(each, request));

        if (found is null)
            return new MeasuringOutcome.Refused(
                StatusCodes.Status404NotFound,
                "the track has no marked stretch like that; give the range as it was typed, or startSeconds and endSeconds"
            );

        store.RemoveStretch(row.Song, found);
        actions.Record(row.TrackKey, UserActionKind.MarkCleared, Label, by: by);

        return new MeasuringOutcome.Changed(reader.Of(row));
    }

    private static bool Matches(MeasuringStretch stretch, MeasuringExclusionRequest request) =>
        request.Range is { } range
            ? string.Equals(stretch.Typed, range.Trim(), StringComparison.OrdinalIgnoreCase)
            : request.StartSeconds is { } start
                && request.EndSeconds is { } end
                && Math.Abs(stretch.StartSeconds - start) <= SameStretch
                && Math.Abs(stretch.EndSeconds - end) <= SameStretch;

    private string? Stretch(
        TrackRow row,
        MeasuringExclusionRequest request,
        string reason,
        out MeasuringStretch? stretch
    )
    {
        stretch = null;

        if (request.Range is { } range)
        {
            var group = warps.GroupOf(row);

            return MeasuringStretches.TryRead(range, reason, group, out stretch)
                ? null
                : MeasuringStretches.Refusal(range, group);
        }

        if (
            request is not { StartSeconds: { } start, EndSeconds: { } end }
            || start < 0
            || end <= start
        )
            return "give wholeTrack, or a range as typed on the track page, or startSeconds and endSeconds with the end after the start";

        stretch = new MeasuringStretch
        {
            StartSeconds = start,
            EndSeconds = end,
            Typed = $"{TempoFormat.Clock(start)}–{TempoFormat.Clock(end)}",
            Reason = reason,
        };

        return null;
    }

    private static string? Asker(MeasuringExclusionRequest request) =>
        request.RequestedBy?.Trim() is { Length: > 0 } by ? by : null;

    private static MeasuringOutcome.Refused NoOne =>
        Bad("requestedBy is required: name who is asking, such as \"agent: coordination\"");

    private static MeasuringOutcome.Refused Bad(string why) =>
        new(StatusCodes.Status400BadRequest, why);
}

public abstract record MeasuringOutcome
{
    private MeasuringOutcome() { }

    public sealed record Changed(TrackExclusion Result) : MeasuringOutcome;

    public sealed record Refused(int Status, string Why) : MeasuringOutcome;
}

/// <summary>What the track page's strip saves: the whole track or one stretch, and why.</summary>
public sealed record MeasuringExclusionRequest
{
    /// <summary>Who is asking, as free text: <c>agent: coordination</c>, <c>maintainer</c>.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>True to mark the whole track, which replaces any stretches.</summary>
    public bool? WholeTrack { get; init; }

    /// <summary>The stretch as the strip takes it: bars in Live's ruler (<c>183–191</c>) when the track has a warp, <c>2:22–3:39</c> when it has none.</summary>
    public string? Range { get; init; }

    /// <summary>The stretch in seconds of the source file, in place of <see cref="Range"/>.</summary>
    public double? StartSeconds { get; init; }

    public double? EndSeconds { get; init; }

    /// <summary>Why the track or stretch is not fit for measuring; required to mark, unused to remove.</summary>
    public string? Reason { get; init; }
}
