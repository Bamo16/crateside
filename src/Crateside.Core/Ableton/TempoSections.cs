namespace Crateside.Core.Ableton;

/// <summary>A warp's bars split into stretches at one tempo, and whether it was played to a straight grid (ADR 0116).</summary>
/// <param name="Tempos">Each tempo held for a section's length, most bars first; a section returning to an earlier tempo adds to it.</param>
/// <param name="Parts">Every stretch in order, the drifting stretch of a partly drifting warp carved out as its own.</param>
public sealed record TempoSections(
    Playing Playing,
    IReadOnlyList<SectionTempo> Tempos,
    IReadOnlyList<TempoPart> Parts
)
{
    /// <summary>A stretch shorter than this is a minor part: an intro, outro, break or ramp.</summary>
    public const int SectionBars = 16;

    /// <summary>A bar in a straight run this long or longer holds a straight tempo (ADR 0038).</summary>
    private const int StraightBars = 8;

    private const double SteadyBand = 0.02;
    private const double DriftingBand = 0.10;

    // A loose stretch whose 4-bar tempos spread wider than this is a ramp between sections, not drift.
    private const double DriftStretchBand = 0.10;

    private const int BarsPerWindow = 4;

    public static TempoSections Empty { get; } = new(Playing.Steady, [], []);

    /// <summary>The sections of <paramref name="bars"/>, given the straight runs each bar belongs to.</summary>
    internal static TempoSections Of(IReadOnlyList<SectionBar> bars, IReadOnlyList<Range> runs)
    {
        var audible = Enumerable.Range(0, bars.Count).Where(i => !bars[i].IsSilent).ToArray()
            is { Length: > 0 } heard
            ? heard
            : [.. Enumerable.Range(0, bars.Count)];

        if (audible.Length is 0)
            return Empty;

        var runOf = new int[bars.Count];

        for (var run = 0; run < runs.Count; run++)
        {
            var (start, length) = runs[run].GetOffsetAndLength(bars.Count);

            for (var i = start; i < start + length; i++)
                runOf[i] = run;
        }

        var straightRuns = audible
            .GroupBy(i => runOf[i])
            .Where(run => run.Count() >= StraightBars)
            .ToDictionary(run => run.Key, run => Median([.. run.Select(i => bars[i].Bpm)]));

        var straight = audible.Select(i => straightRuns.ContainsKey(runOf[i])).ToArray();
        var levels = audible
            .Select(
                (bar, k) =>
                    straight[k]
                        ? straightRuns[runOf[bar]]
                        : Median([.. audible[Around(k, audible.Length)].Select(i => bars[i].Bpm)])
            )
            .ToArray();

        var segments = Segments(levels, straight);
        var tempos = TemposOf(segments, levels, straight, out var tempoOf);
        var stretch = DriftingStretch(audible, straight, bars);

        var playing =
            straight.Count(isStraight => isStraight) * 2 < audible.Length ? Playing.Drifts
            : stretch is not null ? Playing.PartDrifts
            : Playing.Steady;

        var parts = PartsOf(
            segments,
            tempoOf,
            levels,
            straight,
            playing is Playing.PartDrifts ? stretch : null,
            audible,
            bars
        );

        return new(playing, tempos, parts);
    }

    /// <summary>The 16 audible bars around bar <paramref name="k"/>, fewer near the ends.</summary>
    private static Range Around(int k, int count)
    {
        var low = Math.Max(0, k - SectionBars / 2);
        var high = Math.Min(count, low + SectionBars);

        return Math.Max(0, high - SectionBars)..high;
    }

    /// <summary>Greedy stretches whose levels stay within the band: 2% while mostly straight, 10% otherwise.</summary>
    private static List<Range> Segments(double[] levels, bool[] straight)
    {
        List<Range> segments = [];
        var (start, low, high, straightCount) = (0, levels[0], levels[0], straight[0] ? 1 : 0);

        for (var k = 1; k < levels.Length; k++)
        {
            var (newLow, newHigh) = (Math.Min(low, levels[k]), Math.Max(high, levels[k]));
            var steady = straight[k] && straightCount * 2 >= k - start;

            if (newHigh / newLow - 1 >= (steady ? SteadyBand : DriftingBand))
            {
                segments.Add(start..k);
                (start, newLow, newHigh, straightCount) = (k, levels[k], levels[k], 0);
            }

            (low, high) = (newLow, newHigh);

            if (straight[k])
                straightCount++;
        }

        segments.Add(start..levels.Length);

        return segments;
    }

    /// <summary>The sections' tempos, longest first; a section inside another's range (a chorus after a bridge) joins it.</summary>
    private static List<SectionTempo> TemposOf(
        List<Range> segments,
        double[] levels,
        bool[] straight,
        out Dictionary<int, int> tempoOf
    )
    {
        var sections = segments
            .Select((range, index) => (Index: index, Range: range))
            .Where(section => Length(section.Range) >= SectionBars)
            .Select(section =>
            {
                var span = levels[section.Range];

                return (
                    section.Index,
                    Bpm: Median(span),
                    Bars: span.Length,
                    Drifts: straight[section.Range].Count(isStraight => isStraight) * 2
                        < span.Length,
                    Low: span.Min() / 1.01,
                    High: span.Max() * 1.01
                );
            })
            .OrderByDescending(section => section.Bars)
            .ToList();

        List<(SectionTempo Tempo, double Low, double High)> tempos = [];
        tempoOf = [];

        foreach (var section in sections)
        {
            var same = tempos.FindIndex(tempo =>
                tempo.Low <= section.Bpm
                && section.Bpm <= tempo.High
                && section.Low <= tempo.Tempo.Bpm
                && tempo.Tempo.Bpm <= section.High
            );

            if (same < 0)
            {
                tempos.Add(
                    (new(section.Bpm, section.Bars, section.Drifts), section.Low, section.High)
                );
                tempoOf[section.Index] = tempos.Count - 1;
            }
            else
            {
                tempos[same] = tempos[same] with
                {
                    Tempo = tempos[same].Tempo with
                    {
                        Bars = tempos[same].Tempo.Bars + section.Bars,
                    },
                };
                tempoOf[section.Index] = same;
            }
        }

        return [.. tempos.Select(tempo => tempo.Tempo)];
    }

    /// <summary>The longest run of 16 or more audible bars off any straight run whose 4-bar tempos stay within 10%.</summary>
    private static Range? DriftingStretch(
        int[] audible,
        bool[] straight,
        IReadOnlyList<SectionBar> bars
    )
    {
        Range? longest = null;
        var start = 0;

        for (var k = 0; k <= audible.Length; k++)
        {
            if (k < audible.Length && !straight[k])
                continue;

            if (
                k - start >= SectionBars
                && k - start > (longest is { } found ? Length(found) : 0)
                && HoldsAsDrift(audible[start..k], bars)
            )
                longest = start..k;

            start = k + 1;
        }

        return longest;
    }

    private static bool HoldsAsDrift(int[] stretch, IReadOnlyList<SectionBar> bars)
    {
        var windows = Enumerable
            .Range(0, (stretch.Length - BarsPerWindow) / BarsPerWindow + 1)
            .Select(w =>
                BarsPerWindow
                / stretch[(w * BarsPerWindow)..(w * BarsPerWindow + BarsPerWindow)]
                    .Sum(i => 1 / bars[i].Bpm)
            )
            .ToArray();

        return (windows.Max() - windows.Min()) / Median(windows) < DriftStretchBand;
    }

    /// <summary>The segments in order, with the drifting stretch cut out of whatever it overlaps.</summary>
    private static List<TempoPart> PartsOf(
        List<Range> segments,
        Dictionary<int, int> tempoOf,
        double[] levels,
        bool[] straight,
        Range? stretch,
        int[] audible,
        IReadOnlyList<SectionBar> bars
    )
    {
        List<TempoPart> parts = [];
        HashSet<int> seen = [];
        var (loose, looseEnd) = stretch is { } drifting
            ? (drifting.Start.Value, drifting.End.Value)
            : (int.MaxValue, int.MaxValue);
        var looseAdded = false;

        for (var index = 0; index < segments.Count; index++)
        {
            var (start, end) = (segments[index].Start.Value, segments[index].End.Value);
            int? tempo = tempoOf.TryGetValue(index, out var held) ? held : null;

            foreach (var (from, to) in Pieces(start, end, loose, looseEnd))
            {
                if (from == loose)
                {
                    if (!looseAdded)
                        parts.Add(Part(loose, looseEnd, null, TempoPartKind.Drifting, false));

                    looseAdded = true;

                    continue;
                }

                var kind = tempo is null ? TempoPartKind.Minor : TempoPartKind.Section;
                var again = tempo is { } earlier && !seen.Add(earlier);
                parts.Add(Part(from, to, tempo, kind, again));
            }
        }

        return parts;

        TempoPart Part(int from, int to, int? tempo, TempoPartKind kind, bool again) =>
            new(
                bars[audible[from]].Start,
                bars[audible[to - 1]].End,
                Median(levels[from..to]),
                to - from,
                kind is TempoPartKind.Drifting
                    || straight[from..to].Count(isStraight => isStraight) * 2 < to - from,
                kind,
                tempo,
                again
            );
    }

    /// <summary>The pieces of <c>start..end</c>: the part before the loose stretch, the stretch, the part after.</summary>
    private static IEnumerable<(int From, int To)> Pieces(
        int start,
        int end,
        int loose,
        int looseEnd
    )
    {
        if (looseEnd <= start || loose >= end)
        {
            yield return (start, end);

            yield break;
        }

        if (start < loose)
            yield return (start, loose);

        yield return (loose, looseEnd);

        if (looseEnd < end)
            yield return (looseEnd, end);
    }

    private static int Length(Range range) => range.End.Value - range.Start.Value;

    internal static double Median(double[] values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;

        return sorted.Length % 2 is 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}

/// <summary>A bar of a warp: its tempo, whether it is silent, and where it lies in seconds.</summary>
internal readonly record struct SectionBar(double Bpm, bool IsSilent, double Start, double End);

/// <summary>How a warp was played, read from its share of bars in straight runs (ADR 0116).</summary>
public enum Playing
{
    /// <summary>Half or more of its bars straight, and no 16-bar stretch off them.</summary>
    Steady,

    /// <summary>Half or more straight, but one stretch of 16 bars or more drifts.</summary>
    PartDrifts,

    /// <summary>Under half its bars straight: played without a click.</summary>
    Drifts,
}

/// <summary>A tempo some section holds, and the audible bars at it across the track.</summary>
public readonly record struct SectionTempo(double Bpm, int Bars, bool Drifts);

public enum TempoPartKind
{
    /// <summary>A section of 16 bars or more at one of the track's tempos.</summary>
    Section,

    /// <summary>Under 16 bars: an intro, outro, break or ramp.</summary>
    Minor,

    /// <summary>The loose stretch of a partly drifting warp.</summary>
    Drifting,
}

/// <summary>A stretch of a warp, in seconds from the file's start, at the median of its bars' levels.</summary>
/// <param name="Tempo">The index into <see cref="TempoSections.Tempos"/>, for a section.</param>
/// <param name="Again">A section returning to a tempo an earlier one held.</param>
public readonly record struct TempoPart(
    double Start,
    double End,
    double Bpm,
    int Bars,
    bool Drifts,
    TempoPartKind Kind,
    int? Tempo,
    bool Again
);
