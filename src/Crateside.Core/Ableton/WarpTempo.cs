using System.Text.Json.Serialization;
using AbleKit.Analysis;
using Crateside.Core.Tempo;
using Crateside.Core.Warps;

namespace Crateside.Core.Ableton;

/// <summary>The tempo a finished warp holds, read bar by bar across its default clip (ADR 0038, 0116).</summary>
/// <param name="Bpm">The longest section's tempo where there are two; else the median bar of a drifting warp, or the stable tempo that holds for the most bars.</param>
/// <param name="Low">The slowest audible bar.</param>
/// <param name="High">The fastest audible bar.</param>
/// <param name="Stable">Each stable tempo and its audible bars, most bars first.</param>
public sealed record WarpTempo(
    double Bpm,
    TempoShape Shape,
    double Low,
    double High,
    IReadOnlyList<StableTempo> Stable
)
{
    private const int BeatsPerBar = 4;
    private const int MinStableBars = 8;
    private const double FitTolerance = 0.003;
    private const double SameTempo = 0.05;
    private const int BarsPerWindow = 4;

    /// <summary>−50 dBFS.</summary>
    private const float SilencePeak = 0.00316f;

    public TempoSections Sections { get; init; } =
        new(Shape is TempoShape.Drifting ? Playing.Drifts : Playing.Steady, [], []);

    /// <summary>The bars <see cref="StableTempo.Bars"/> counts against, so a main tempo's share of the track.</summary>
    public int AudibleBars { get; init; }

    /// <summary>Each audible run of four bars and its tempo, where a drifting warp's range is read.</summary>
    public IReadOnlyList<TempoWindow> Windows { get; init; } = [];

    /// <summary>The first and last bar line the clip spans, so a steady warp's beat at any time can be read off it.</summary>
    public GridLine? Line { get; init; }

    /// <summary>Where the default clip starts on Live's ruler (ADR 0072).</summary>
    public ClipStartPosition? ClipStart { get; init; }

    /// <summary>The time signature the sidecar holds, as <c>n/d</c>; null when it is 4/4 or unread.</summary>
    public string? Meter { get; init; }

    /// <summary>Where a steady warp's grid sits against the audio's transients; null for any other shape (ADR 0050).</summary>
    public WarpGrid? Grid { get; init; }

    /// <summary>The tempo of a saved warp; null when the default clip was never saved.</summary>
    public static WarpTempo? Of(AnalysisFile analysis, int sampleRate) =>
        analysis.DefaultClip is { } clip
        && Of(clip, analysis.Warp, analysis.Audio.Overview, sampleRate) is { } tempo
            ? (
                tempo is { Shape: TempoShape.Steady }
                    ? tempo with
                    {
                        Grid = TrueUpDecision.GridOf(analysis, sampleRate),
                    }
                    : tempo
            ) with
            {
                Meter = analysis.Warp.TimeSignature switch
                {
                    { Numerator: 4, Denominator: 4 } => null,
                    var signature => $"{signature.Numerator}/{signature.Denominator}",
                },
                ClipStart = ClipStartPosition.Of(
                    clip.Start,
                    BarRuler.Of(analysis.Warp.TimeSignature)
                ),
            }
            : null;

    /// <summary>The tempo across <paramref name="clip"/>; bars <paramref name="overview"/> shows silent are set aside.</summary>
    public static WarpTempo? Of(
        DefaultClip clip,
        Warp warp,
        SampleOverview? overview,
        int sampleRate
    )
    {
        // A Warp-off clip carries the marker pair Live needs; its spacing is no tempo of the user's.
        if (warp is not { IsWarped: true, Markers.Count: > 1 })
            return null;

        var first = Math.Floor(clip.Start / BeatsPerBar) * BeatsPerBar;
        var lines = Enumerable
            .Range(0, (int)((clip.End - first) / BeatsPerBar) + 1)
            .Select(bar => first + bar * BeatsPerBar)
            .Select(beat => (Beat: beat, Seconds: warp.SecondsAt(beat)!.Value))
            .ToArray();

        if (lines.Length < 2)
            return null;

        var bars = lines
            .Zip(lines.Skip(1))
            .Select(pair => new SectionBar(
                BeatsPerBar * 60 / (pair.Second.Seconds - pair.First.Seconds),
                IsSilent(overview, pair.First.Seconds, pair.Second.Seconds, sampleRate),
                pair.First.Seconds,
                pair.Second.Seconds
            ))
            .ToArray();

        var audible = Audible(bars);
        var runs = Runs(lines).ToList();
        var stable = runs.Select(run => bars[run])
            .Where(run => run.Count(bar => !bar.IsSilent) >= MinStableBars)
            .Select(run => new StableTempo(Median(Audible(run)), run.Count(bar => !bar.IsSilent)))
            .Aggregate(new List<StableTempo>(), Group)
            .OrderByDescending(tempo => tempo.Bars)
            .ToList();
        var sections = TempoSections.Of(bars, runs);

        WarpTempo tempo = stable switch
        {
            [] => new(Median(audible), TempoShape.Drifting, audible.Min(), audible.Max(), []),
            [var main, ..] => new(
                main.Bpm,
                runs.Count is 1 ? TempoShape.Steady : TempoShape.MostlySteady,
                audible.Min(),
                audible.Max(),
                stable
            ),
        };

        return tempo with
        {
            Bpm = sections switch
            {
                { Tempos: [var longest, _, ..] } => longest.Bpm,
                { Playing: Playing.Drifts } => Median(audible),
                _ => tempo.Bpm,
            },
            Sections = sections,
            AudibleBars = audible.Length,
            Windows = WindowsOf(lines, overview, sampleRate),
            Line = new GridLine(lines[0].Seconds, lines[0].Beat, lines[^1].Seconds, lines[^1].Beat),
        };
    }

    /// <summary>
    /// The tempo of each audible run of four bars, from its bar lines: a downbeat marker 25 ms off
    /// moves four bars' tempo about 0.3%, where one bar's would move 1.3%.
    /// </summary>
    private static TempoWindow[] WindowsOf(
        (double Beat, double Seconds)[] lines,
        SampleOverview? overview,
        int sampleRate
    ) =>
        [
            .. Enumerable
                .Range(0, (lines.Length - 1) / BarsPerWindow)
                .Select(i =>
                    (
                        From: lines[i * BarsPerWindow].Seconds,
                        To: lines[(i + 1) * BarsPerWindow].Seconds
                    )
                )
                .Where(window => !IsSilent(overview, window.From, window.To, sampleRate))
                .Select(window => new TempoWindow(
                    window.From,
                    window.To,
                    BarsPerWindow * BeatsPerBar * 60 / (window.To - window.From)
                )),
        ];

    private static bool IsSilent(
        SampleOverview? overview,
        double from,
        double to,
        int sampleRate
    ) =>
        overview is not null
        && overview.PeakBetween((long)(from * sampleRate), (long)(to * sampleRate)) < SilencePeak;

    /// <summary>The bar tempos, or all of them when every bar is silent.</summary>
    private static double[] Audible(IReadOnlyList<SectionBar> bars) =>
        bars.Where(bar => !bar.IsSilent).Select(bar => bar.Bpm).ToArray() is { Length: > 0 } heard
            ? heard
            : [.. bars.Select(bar => bar.Bpm)];

    /// <summary>
    /// Consecutive bars one tempo fits, taken greedily from the start: each run grows while a
    /// straight line through its bar lines stays within the tolerance.
    /// </summary>
    private static IEnumerable<Range> Runs((double Beat, double Seconds)[] lines)
    {
        var start = 0;

        while (start < lines.Length - 1)
        {
            var end = start + 1;

            while (end < lines.Length - 1 && Fits(lines.AsSpan(start..(end + 2))))
                end++;

            yield return start..end;

            start = end;
        }
    }

    private static bool Fits(ReadOnlySpan<(double Beat, double Seconds)> lines)
    {
        double beats = 0,
            seconds = 0;

        foreach (var (beat, second) in lines)
        {
            beats += beat;
            seconds += second;
        }

        var (meanBeat, meanSeconds) = (beats / lines.Length, seconds / lines.Length);
        double covariance = 0,
            variance = 0;

        foreach (var (beat, second) in lines)
        {
            covariance += (beat - meanBeat) * (second - meanSeconds);
            variance += (beat - meanBeat) * (beat - meanBeat);
        }

        var slope = covariance / variance;

        foreach (var (beat, second) in lines)
            if (Math.Abs(second - (meanSeconds + slope * (beat - meanBeat))) > FitTolerance)
                return false;

        return true;
    }

    private static List<StableTempo> Group(List<StableTempo> groups, StableTempo run)
    {
        var index = groups.FindIndex(group => Math.Abs(group.Bpm - run.Bpm) <= SameTempo);

        if (index < 0)
            groups.Add(run);
        else
            groups[index] = groups[index] with { Bars = groups[index].Bars + run.Bars };

        return groups;
    }

    private static double Median(double[] values) => TempoSections.Median(values);
}

/// <summary>A stretch of the audio and its tempo; times in seconds from the file's start.</summary>
public readonly record struct TempoWindow(double Start, double End, double Bpm);

/// <summary>One stable tempo in a warp and how many audible bars hold it.</summary>
public readonly record struct StableTempo(double Bpm, int Bars);

/// <summary>
/// A steady warp checked against the audio: <paramref name="Reason"/> is why it was left, null where
/// <paramref name="TrueBpm"/> would fit better.
/// </summary>
/// <param name="TrueBpm">The tempo that removes the warp's drift, when it is worth retyping.</param>
/// <param name="DriftMs">What the warp drifts over the track at its own tempo, positive when it runs fast.</param>
public sealed record WarpGrid(TrueUpReason? Reason, double? TrueBpm, double DriftMs)
{
    /// <summary>It sits on the audio's grid within what the windows can tell apart.</summary>
    [JsonIgnore]
    public bool Holds => Reason is TrueUpReason.WithinNoise;
}

/// <summary>Two points on a warp's beat line, in seconds into the audio and beats on Live's ruler.</summary>
public sealed record GridLine(
    double FirstSeconds,
    double FirstBeat,
    double LastSeconds,
    double LastBeat
)
{
    /// <summary>The beat at a time, extending the line past either end.</summary>
    public double BeatAt(double seconds) =>
        FirstBeat
        + (seconds - FirstSeconds) * (LastBeat - FirstBeat) / (LastSeconds - FirstSeconds);
}

public enum TempoShape
{
    /// <summary>One tempo across the whole default clip.</summary>
    Steady,

    /// <summary>A main tempo, and a ramp, a drifting stretch or another stable tempo besides.</summary>
    MostlySteady,

    /// <summary>No tempo holds for eight audible bars: nearly always a drifting track.</summary>
    Drifting,
}

/// <summary>Where a default clip starts on Live's ruler, and whether that is a bar line.</summary>
/// <param name="Position">Live's Start field: <c>34</c> on a bar line, else <c>33.2.1</c>.</param>
public sealed record ClipStartPosition(double Beat, string Position, bool OnBarLine)
{
    public static ClipStartPosition Of(double beat, BarRuler ruler) =>
        new(beat, ruler.Position(beat), ruler.IsBarLine(beat));
}
