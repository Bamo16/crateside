using AbleKit.Analysis;
using Crateside.Core.Tracks;

namespace Crateside.Core.Warps;

/// <summary>
/// Moving a default clip's start onto the nearest bar line of Live's ruler without moving anything in
/// the audio (ADR 0129): every marker's beat, and every beat the clip holds, shifts by the same whole
/// amount, so each point of the audio keeps its sound and gains a new beat number.
/// </summary>
public sealed record ClipStartShift(double From, double To, int Bar)
{
    /// <summary>How many beats later every beat number lands.</summary>
    public double Delta => To - From;

    /// <summary>
    /// The edit as the warp view's draft holds it: the grid sits <see cref="Delta"/> beats earlier under the
    /// audio (its beats count that many more) and the clip starts on <see cref="Bar"/>, so the existing save
    /// writes the markers, the clip's loop and end, and each added source from it.
    /// </summary>
    public WarpDraft Draft => new WarpDraft { BarShift = -Delta }.WithClipStart(Bar);
}

public static class ClipStartTrueUp
{
    // A beat read back from seconds is a hair off the sixteenth note it sits on.
    private const double Hair = 1e-4;

    /// <summary>
    /// The shift that puts the file's default clip start on a bar line: the nearest one, the later of two
    /// equally near. Null when the file has no warp or default clip, or the start is already on a bar line.
    /// </summary>
    public static ClipStartShift? Of(AnalysisFile file)
    {
        if (file.Warp.Markers is not { Count: > 1 } || file.DefaultClip is not { } clip)
            return null;

        var ruler = BarRuler.Of(file.Warp.TimeSignature);

        if (ruler.IsBarLine(clip.Start))
            return null;

        var start = Settled(clip.Start);
        var index = (int)Math.Floor(start / ruler.BeatsPerBar + 0.5 + 1e-9);

        return new ClipStartShift(start, index * ruler.BeatsPerBar, BarRuler.Number(index));
    }

    /// <summary>
    /// The tracks with a default clip off a bar line, split by whether a true-up may touch them: only a track
    /// whose files are all in the library; one still in Staging (or with a warp guide waiting) is unfinished.
    /// </summary>
    public static (IReadOnlyList<TrackRow> Eligible, IReadOnlyList<TrackRow> InStaging) Select(
        IEnumerable<TrackRow> rows
    )
    {
        var flagged = rows.Where(row => row.ClipStartsOffBarLine).ToList();

        return (
            [.. flagged.Where(row => row.Home is FileHome.Library)],
            [.. flagged.Where(row => row.Home is not FileHome.Library)]
        );
    }

    private static double Settled(double beat)
    {
        var sixteenth = Math.Round(beat * 4) / 4;

        return Math.Abs(beat - sixteenth) < Hair ? sixteenth : beat;
    }
}
