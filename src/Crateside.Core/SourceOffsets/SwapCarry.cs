using System.Globalization;
using AbleKit.Analysis;
using Crateside.Core.Warps;

namespace Crateside.Core.SourceOffsets;

/// <summary>What a swap carries of the warp the user made (ADR 0126, rules 6 to 8).</summary>
public enum CarryKind
{
    /// <summary>Nothing of the warp: it is not carried, and <see cref="CarryPlan.WhyNot"/> says why.</summary>
    Nothing,

    /// <summary>The warp is the auto warp plus a clip start: the auto warp is made again, the clip start is carried.</summary>
    ClipStartOnly,

    /// <summary>Hand markers, each moved by its own run.</summary>
    HandWarp,
}

/// <summary>A moment of the old mix that could not be carried, and why.</summary>
public sealed record NotCarried(string What, double Seconds, string Why);

/// <summary>
/// The user's warp on the new file's timeline. Times are seconds into the new file; the clip start
/// is not yet on a bar line (see <see cref="SwapCarry.SnapToBar"/>).
/// </summary>
public sealed record CarryPlan(
    CarryKind Kind,
    double? ClipStartSeconds,
    IReadOnlyList<WarpMarker> Markers,
    IReadOnlyList<NotCarried> NotCarried,
    string? WhyNot
)
{
    public bool CarriesAnything => Kind is not CarryKind.Nothing || ClipStartSeconds is not null;
}

/// <summary>
/// Moves what the user made onto another version of the same mix, each point by the run of the
/// measurement that covers it (ADR 0126). Pure: no files, no audio.
/// </summary>
public static class SwapCarry
{
    /// <summary>A bar line this close to a carried clip start, in beats, takes it (ADR 0126, rule 6).</summary>
    public const double SnapBeats = 0.25;

    private const double HiddenMarkerBeats = 1.0 / 32;

    /// <summary>
    /// Plans the carry of one saved warp.
    /// </summary>
    /// <param name="reading">The new file measured against the current mix.</param>
    /// <param name="saved">The sidecar the user saved on the old stem, on the mix's timeline.</param>
    /// <param name="savedOver">The auto warp it was saved over, when crateside wrote one.</param>
    /// <param name="sourceSeconds">The new file's length.</param>
    public static CarryPlan Plan(
        OffsetReading reading,
        AnalysisFile saved,
        WrittenAutoWarp? savedOver,
        double sourceSeconds
    )
    {
        var ruler = BarRuler.Of(saved.Warp.TimeSignature);
        var clipStart = saved.DefaultClip is { Start: var beat }
            ? saved.Warp.SecondsAt(beat)
            : null;
        List<NotCarried> notCarried = [];
        double? clipStartNew = null;

        if (clipStart is { } start)
        {
            if (MovePoint(reading, start) is { } moved)
                clipStartNew = moved;
            else
                notCarried.Add(
                    new NotCarried(
                        "the clip start",
                        start,
                        $"it lies in {Uncovered(reading, start, sourceSeconds)}, which no run covers"
                    )
                );
        }

        if (savedOver is not null && IsAutoWarpPlusClipStart(saved.Warp.Markers, savedOver))
            return new CarryPlan(CarryKind.ClipStartOnly, clipStartNew, [], notCarried, null);

        // crateside's own /2 and ×2 on its auto warp is no hand work: its two markers move by their run
        // like any, so it needs no single offset (#268).
        var ownTransform = savedOver is not null && IsScaledAutoWarp(saved.Warp.Markers, savedOver);

        if (reading.Verdict is not OffsetVerdict.Aligned && !ownTransform)
            return Refused(
                clipStartNew,
                notCarried,
                "its markers were moved by hand, and the new file is not on one offset with the mix"
            );

        List<WarpMarker> moves = [];

        for (var i = 0; i < saved.Warp.Markers.Count; i++)
        {
            var marker = saved.Warp.Markers[i];

            if (MovePoint(reading, marker.Seconds) is { } to)
            {
                moves.Add(marker with { Seconds = to });

                continue;
            }

            var named =
                $"marker {i + 1} (at {ruler.Position(marker.Beat)}) lies in "
                + $"{Uncovered(reading, marker.Seconds, sourceSeconds)}, which no run covers";

            return Refused(
                clipStartNew,
                [
                    .. notCarried,
                    new NotCarried($"marker {i + 1}", marker.Seconds, "no run covers it"),
                ],
                $"its markers were moved by hand, and {named}"
            );
        }

        var carried = Markers(saved.Warp, moves, sourceSeconds);

        return carried is null
            ? Refused(clipStartNew, notCarried, "none of its markers lies inside the new file")
            : new CarryPlan(CarryKind.HandWarp, clipStartNew, carried, notCarried, null);
    }

    /// <summary>
    /// The new file's moment for an old time: the old time less the offset of the run covering it.
    /// Null when no run does.
    /// </summary>
    public static double? MovePoint(OffsetReading reading, double oldSeconds)
    {
        foreach (var run in reading.Runs)
        {
            var moved = oldSeconds - ((double)run.Offset / reading.SampleRate);

            if (moved >= run.From - Slack && moved <= run.To + Slack)
                return moved;
        }

        return null;
    }

    // A point on a run's edge is in it; the edge is a window boundary, not a measured cut.
    private const double Slack = 1e-6;

    /// <summary>
    /// A carried moment onto the warp's nearest bar line, in beats; null when no bar line lies
    /// within a quarter beat of it (ADR 0126, rule 6), so the clip start is left unset.
    /// </summary>
    public static double? SnapToBar(Warp warp, double newSeconds)
    {
        if (WarpEdit.BeatAt(warp, newSeconds) is not { } beat)
            return null;

        var perBar = BarRuler.Of(warp.TimeSignature).BeatsPerBar;
        var line = Math.Round(beat / perBar) * perBar;

        return Math.Abs(beat - line) <= SnapBeats ? line : null;
    }

    /// <summary>Whether the markers are the auto warp's own, to within one sample.</summary>
    public static bool IsAutoWarpPlusClipStart(
        IReadOnlyList<WarpMarker> markers,
        WrittenAutoWarp autoWarp,
        int sampleRate = 44_100
    )
    {
        var beatSeconds = 60 / autoWarp.Bpm;
        WarpMarker[] expected =
        [
            new(autoWarp.MarkerSeconds, autoWarp.MarkerBeat),
            new(
                autoWarp.MarkerSeconds + (HiddenMarkerBeats * beatSeconds),
                autoWarp.MarkerBeat + HiddenMarkerBeats
            ),
        ];

        return markers.Count == expected.Length
            && markers
                .Zip(expected)
                .All(pair =>
                    Math.Abs(pair.First.Seconds - pair.Second.Seconds) <= 1.0 / sampleRate
                    && Math.Abs(pair.First.Beat - pair.Second.Beat) <= 1e-6
                );
    }

    /// <summary>
    /// Whether the markers are the auto warp's two, at its seconds, with the tempo halved or doubled
    /// (once or twice) by the warp view's /2 and ×2: the beats between them are scaled, nothing is moved.
    /// </summary>
    public static bool IsScaledAutoWarp(
        IReadOnlyList<WarpMarker> markers,
        WrittenAutoWarp autoWarp,
        int sampleRate = 44_100
    )
    {
        if (markers.Count != 2)
            return false;

        var beatSeconds = 60 / autoWarp.Bpm;
        var onSeconds =
            Math.Abs(markers[0].Seconds - autoWarp.MarkerSeconds) <= 1.0 / sampleRate
            && Math.Abs(
                markers[1].Seconds - (autoWarp.MarkerSeconds + (HiddenMarkerBeats * beatSeconds))
            )
                <= 1.0 / sampleRate;
        var ratio = (markers[1].Beat - markers[0].Beat) / HiddenMarkerBeats;

        return onSeconds
            && Math.Abs(ratio - 1) > 1e-6
            && new[] { 0.25, 0.5, 2, 4 }.Any(factor => Math.Abs(ratio - factor) <= 1e-6);
    }

    private static CarryPlan Refused(
        double? clipStart,
        IReadOnlyList<NotCarried> notCarried,
        string why
    ) => new(CarryKind.Nothing, clipStart, [], notCarried, $"The warp is not carried: {why}.");

    /// <summary>The stretch around a moment that no run covers, said for the page.</summary>
    private static string Uncovered(OffsetReading reading, double oldSeconds, double sourceSeconds)
    {
        var at = oldSeconds - reading.OffsetMilliseconds / 1000;
        var from = reading.Runs.Where(run => run.To <= at).Select(run => run.To).DefaultIfEmpty(0);
        var to = reading
            .Runs.Where(run => run.From >= at)
            .Select(run => run.From)
            .DefaultIfEmpty(sourceSeconds);

        return string.Create(CultureInfo.InvariantCulture, $"{from.Max():0.#}-{to.Min():0.#} s");
    }

    /// <summary>The moved markers with the new file's head and tail handled as ADR 0111 rules 16 to 18 do.</summary>
    private static List<WarpMarker>? Markers(
        Warp old,
        IReadOnlyList<WarpMarker> moved,
        double sourceSeconds
    ) => ShiftedWarp.Markers(old with { Markers = moved }, moved, 0, sourceSeconds);
}
