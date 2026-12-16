using AbleKit.Analysis;

namespace Crateside.Core.Warps;

/// <summary>A scaling of the grid's tempo about a beat that keeps its place in the audio (ADR 0107).</summary>
/// <param name="Factor">Beats per second are multiplied by this: 0.5 halves the tempo.</param>
public readonly record struct TempoStep(double Factor, double AnchorBeat);

/// <summary>
/// The edits the warp view makes to a warp before saving it: the draft. Each kind is kept apart, so
/// the order they were made in does not change the result (ADR 0107).
/// </summary>
public sealed record WarpDraft
{
    /// <summary>How many beats later the grid sits under the audio, in steps of a sixteenth note; negative for earlier.</summary>
    public double BarShift { get; init; }

    public double NudgeMs { get; init; }

    public IReadOnlyList<TempoStep> Tempo { get; init; } = [];

    /// <summary>The clip's start as a whole bar number; null leaves it where it is.</summary>
    public int? ClipStartBar { get; init; }

    /// <summary>
    /// The markers the warp ends up with, as Live shows them (the hidden last one is derived), replacing the
    /// ones it has; the shift, nudge and tempo steps are not applied to them. Null keeps the markers.
    /// </summary>
    public IReadOnlyList<WarpMarker>? Markers { get; init; }

    /// <summary>Whether the draft changes nothing: no shift, nudge, net tempo change, clip start or markers.</summary>
    public bool IsEmpty =>
        BarShift is 0
        && NudgeMs is 0
        && Math.Abs(TempoFactor - 1) < 1e-9
        && ClipStartBar is null
        && Markers is null;

    public double TempoFactor => Tempo.Aggregate(1.0, (factor, step) => factor * step.Factor);

    public WarpDraft Later(double beats) => this with { BarShift = BarShift + beats };

    public WarpDraft Nudged(double ms) => this with { NudgeMs = NudgeMs + ms };

    /// <summary>A step in the other direction about the same beat takes the last one back.</summary>
    public WarpDraft Scaled(double factor, double anchorBeat) =>
        Tempo is [.., { Factor: var last, AnchorBeat: var at }]
        && at == anchorBeat
        && Math.Abs(last * factor - 1) < 1e-9
            ? this with
            {
                Tempo = [.. Tempo.Take(Tempo.Count - 1)],
            }
            : this with
            {
                Tempo = [.. Tempo, new TempoStep(factor, anchorBeat)],
            };

    public WarpDraft WithClipStart(int bar) => this with { ClipStartBar = bar };
}

/// <summary>Applies a <see cref="WarpDraft"/> to a warp's markers and default clip. Pure over AbleKit's types.</summary>
public static class WarpEdit
{
    /// <summary>The clip's start in beats once the draft is applied: a whole bar if the draft set one, else where it was.</summary>
    public static double ClipStartBeat(AnalysisFile file, WarpDraft draft) =>
        draft.ClipStartBar is { } bar
            ? BarRuler.Of(file.Warp.TimeSignature).StartOf(bar)
            : file.DefaultClip?.Start ?? 0;

    /// <summary>The file with the draft's edits made and its default clip saved; the file itself when it has no warp to edit.</summary>
    public static AnalysisFile Apply(AnalysisFile file, WarpDraft draft)
    {
        if (file.Warp.Markers is not { Count: > 1 } markers)
            return file;

        var edited = file.Warp with
        {
            Markers = draft.Markers is { Count: > 1 } replacing
                ? Keeping(markers, WithHiddenLast(replacing))
                :
                [
                    .. markers.Select(marker =>
                        marker with
                        {
                            Seconds = marker.Seconds + draft.NudgeMs / 1000,
                            Beat = Beat(marker.Beat, draft),
                        }
                    ),
                ],
        };
        var start = ClipStartBeat(file, draft);
        var clip = file.Clip;
        var loopStart = Moved(file.Warp, edited, draft, clip.LoopStart);

        return file with
        {
            Warp = edited,
            IsDefaultClipSaved = true,
            Clip = clip with
            {
                LoopStart = clip.LoopOn ? loopStart : start,
                LoopEnd = Moved(file.Warp, edited, draft, clip.LoopEnd),
                HiddenLoopStart = Moved(file.Warp, edited, draft, clip.HiddenLoopStart),
                HiddenLoopEnd = Moved(file.Warp, edited, draft, clip.HiddenLoopEnd),
                OutMarker = Moved(file.Warp, edited, draft, clip.OutMarker),
                SampleOffset = clip.LoopOn ? start - loopStart : clip.SampleOffset,
            },
        };
    }

    /// <summary>Whether two marker lists sit at the same seconds and beats, whatever Live's ids on them.</summary>
    internal static bool SamePositions(
        IReadOnlyList<WarpMarker> left,
        IReadOnlyList<WarpMarker> right
    ) =>
        left.Count == right.Count
        && left.Zip(right).All(pair => pair.First.SamePositionAs(pair.Second));

    /// <summary>
    /// The edited markers, each one that is where a marker of the file already was taken from the file
    /// itself, so that Live's id on it survives; a marker the edit made has no id and is numbered on writing.
    /// </summary>
    private static List<WarpMarker> Keeping(
        IReadOnlyList<WarpMarker> original,
        List<WarpMarker> edited
    ) =>
        [
            .. edited.Select(marker =>
                original
                    .Where(was => was.SamePositionAs(marker))
                    .Cast<WarpMarker?>()
                    .FirstOrDefault()
                ?? marker
            ),
        ];

    /// <summary>The markers Live shows with the one it hides after them: 1/32 beat on, at the last stretch's tempo.</summary>
    private static List<WarpMarker> WithHiddenLast(IReadOnlyList<WarpMarker> shown)
    {
        var (before, last) = (shown[^2], shown[^1]);
        const double step = 1.0 / 32;
        var seconds = step * (last.Seconds - before.Seconds) / (last.Beat - before.Beat);

        return [.. shown, new WarpMarker(last.Seconds + seconds, last.Beat + step)];
    }

    /// <summary>A beat at a time in the audio, extending the first and last stretches past the markers.</summary>
    public static double? BeatAt(Warp warp, double seconds)
    {
        if (warp.Markers is not { Count: > 1 } markers)
            return null;

        var i = 1;

        while (i < markers.Count - 1 && seconds > markers[i].Seconds)
            i++;

        var (from, to) = (markers[i - 1], markers[i]);

        return from.Beat
            + (seconds - from.Seconds) * (to.Beat - from.Beat) / (to.Seconds - from.Seconds);
    }

    private static double Beat(double beat, WarpDraft draft) =>
        draft.Tempo.Aggregate(
            beat,
            (current, step) => step.AnchorBeat + (current - step.AnchorBeat) * step.Factor
        ) - draft.BarShift;

    /// <summary>Where a beat of the old grid lands on the edited one, keeping its place in the audio.</summary>
    private static double Moved(Warp from, Warp to, WarpDraft draft, double beat) =>
        from.SecondsAt(beat) is { } seconds
            ? BeatAt(to, seconds + draft.NudgeMs / 1000) ?? beat
            : beat;
}

/// <summary>How far one press of the Bar buttons moves bar 1: a beat, an eighth note or a sixteenth note.</summary>
public enum BarStep
{
    Quarter,
    Eighth,
    Sixteenth,
}

public static class BarSteps
{
    public static double Beats(this BarStep step) =>
        step switch
        {
            BarStep.Eighth => 0.5,
            BarStep.Sixteenth => 0.25,
            _ => 1,
        };

    /// <summary>The step as the buttons say it: "a beat", "an eighth", "a sixteenth".</summary>
    public static string Said(this BarStep step) =>
        step switch
        {
            BarStep.Eighth => "an eighth",
            BarStep.Sixteenth => "a sixteenth",
            _ => "a beat",
        };
}
