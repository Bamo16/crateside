using System.Globalization;
using Crateside.Core.Ableton;
using Crateside.Core.Library;
using Humanizer;

namespace Crateside.Core.Tempo;

/// <summary>The one place a BPM becomes text; a test fails if a page formats one itself (ADR 0049, handoff 13).</summary>
public static class TempoFormat
{
    private const string FromWarp = "from your warp";
    private const string FromReading = "crateside's reading";
    private const string FromEstimate = "ledger's estimate";
    private const double RelatedWithin = 2;

    /// <summary>A short part this long or longer is named on Track details.</summary>
    private const int MinorPartBars = 4;

    // Straight runs this close to the main tempo are splices of it, not another tempo.
    private const double SpliceWithin = 0.02;

    /// <summary>From this many ms by the end an off-tempo warp is worth truing up, and its mark is filled.</summary>
    public const double FilledAtMs = 10;

    private static readonly (double Multiple, string Words)[] Relations =
    [
        (1, "agrees"),
        (0.5, "half of it"),
        (2, "double it"),
        (2.0 / 3, "two-thirds of it"),
        (3.0 / 4, "three-quarters of it"),
        (4.0 / 3, "four-thirds of it"),
        (3.0 / 2, "one and a half times it"),
    ];

    public static FormattedTempo Format(TrackTempo tempo) =>
        new(
            Text(tempo),
            tempo.Drifts,
            tempo.Source is TempoSource.Estimate,
            Note(tempo),
            Flag(tempo),
            Brief(tempo),
            Mark(tempo),
            Explanation(tempo)
        );

    /// <summary>Where the figure comes from, in a word, for the wide Tracks column.</summary>
    public static string SourceWord(TrackTempo tempo) =>
        tempo.Source switch
        {
            TempoSource.Warp => "warp",
            TempoSource.Reading => "reading",
            TempoSource.Estimate => "estimate",
            TempoSource.Typed => "typed",
            _ => string.Empty,
        };

    /// <summary>The tempo a source page states, which is never vouched for: <c>~138</c>.</summary>
    public static string PageStated(double bpm) => $"~{Whole(bpm)}";

    /// <summary>A bin of the tempo chart: whole numbers, no marks.</summary>
    public static string Bin(int low, int high) => $"{low}–{high}";

    /// <summary>A tempo shared by enough songs to be called out, and how many share it.</summary>
    public static string Peak(int bpm, int songs) => $"{bpm} ×{songs}";

    /// <summary>The slowest to the fastest of several tempos, rounded outward; one tempo alone is written as itself.</summary>
    public static string? Range(IEnumerable<TrackTempo> tempos) =>
        tempos.ToList() switch
        {
            [] => null,
            var all
                when all.MinBy(tempo => tempo.Value) is { } slowest
                    && all.MaxBy(tempo => tempo.Value) is { } fastest
                    && slowest.Value == fastest.Value => Text(slowest),
            var all => Span(all.Min(tempo => tempo.Value), all.Max(tempo => tempo.Value)),
        };

    /// <summary>How a window of the tempo strip reads on hover: <c>2:30–2:38 · ~112</c>.</summary>
    public static string Window(TempoWindow window) =>
        $"{Clock(window.Start)}–{Clock(window.End)} · ~{Whole(window.Bpm)}";

    public static string Clock(double seconds)
    {
        var whole = (int)Math.Round(seconds, MidpointRounding.AwayFromZero);

        return $"{whole / 60}:{whole % 60:00}";
    }

    /// <summary>A whole number for the edge of a strip or a range, rounded <paramref name="up"/> or down.</summary>
    public static int Edge(double bpm, bool up) => (int)(up ? Math.Ceiling(bpm) : Math.Floor(bpm));

    /// <summary>The headline's other sources, each as it would read alone and how it relates to the headline.</summary>
    public static IReadOnlyList<SourceLine> Others(TrackTempo headline) =>
        headline.Source is TempoSource.Typed
            ? []
            :
            [
                .. new[] { TempoSource.Warp, TempoSource.Reading, TempoSource.Estimate }
                    .Where(source => source != headline.Source)
                    .Select(source => Line(headline, source))
                    .OfType<SourceLine>(),
            ];

    private static SourceLine? Line(TrackTempo headline, TempoSource source) =>
        (source, headline.From(source)) switch
        {
            (TempoSource.Warp, null) => new("Your warp", null, "not warped yet", false),
            (TempoSource.Reading, null) => new(FromReading, null, "not read yet", false),
            (_, null) => null,
            (_, { } other) => Relation(other.Measured, headline.Measured) is { } words
                ? new(Label(source), Format(other), words, false)
                : new(Label(source), Format(other), "conflict", true),
        };

    private static string? Relation(double other, double headline) =>
        Relations
            .Where(relation => Math.Abs(other - headline * relation.Multiple) <= RelatedWithin)
            .Select(relation => relation.Words)
            .FirstOrDefault();

    private static string Label(TempoSource source) =>
        source switch
        {
            TempoSource.Warp => "Your warp",
            TempoSource.Reading => FromReading,
            _ => FromEstimate,
        };

    /// <summary>Where the figure comes from, as its colour says it: the user's warp, their turn, or neither (ADR 0116).</summary>
    public static FigureTone Tone(TrackTempo tempo, bool yourTurn) =>
        (yourTurn, tempo.Source) switch
        {
            (true, _) => FigureTone.YourTurn,
            (_, TempoSource.Warp or TempoSource.Typed) => FigureTone.Warp,
            _ => FigureTone.Dim,
        };

    /// <summary>Track details draws a tempo strip: the tempo has a chip, or its warp a short part worth naming.</summary>
    public static bool HasStrip(TrackTempo tempo) =>
        tempo.Windows.Count > 0 && (Flag(tempo) is not null || Brackets(tempo).Count > 0);

    /// <summary>The brackets under a tempo strip, one per part, where the warp has sections to mark; empty otherwise.</summary>
    public static IReadOnlyList<StripBracket> Brackets(TrackTempo tempo) =>
        tempo is { Source: TempoSource.Warp, Warp.Sections.Parts: { Count: > 1 } parts }
        && (tempo.Tempos.Count > 1 || tempo.PartDrifts || (!tempo.Drifts && Minor(parts).Any()))
            ?
            [
                .. parts.Select(
                    (part, index) =>
                        new StripBracket(
                            part.Start,
                            part.End,
                            BracketLabel(part, index, parts.Count),
                            part.Kind is TempoPartKind.Minor
                        )
                ),
            ]
            : [];

    private static string BracketLabel(TempoPart part, int index, int count) =>
        part switch
        {
            { Kind: TempoPartKind.Drifting } => Join("drifts", "bar".ToQuantity(part.Bars)),
            { Kind: TempoPartKind.Minor, Bars: < MinorPartBars } => string.Empty,
            { Kind: TempoPartKind.Minor } => Join(
                Placement(index, count),
                "bar".ToQuantity(part.Bars)
            ),
            { Again: true } =>
                $"{Join(SectionFigure(part.Bpm, part.Drifts), "bar".ToQuantity(part.Bars))} again",
            _ => Join(SectionFigure(part.Bpm, part.Drifts), "bar".ToQuantity(part.Bars)),
        };

    private static string Text(TrackTempo tempo) =>
        tempo switch
        {
            { IsVouched: true } => Hundredths(tempo.Value),
            { Drifts: true } => $"~{Whole(tempo.Value)}",
            _ => Whole(tempo.Value).ToString(CultureInfo.InvariantCulture),
        };

    /// <summary>Always two decimals, as Live's tempo field: <c>128.00</c>, <c>128.02</c> (ADR 0116).</summary>
    private static string Hundredths(double bpm) =>
        Math.Round(bpm, 2, MidpointRounding.AwayFromZero)
            .ToString("0.00", CultureInfo.InvariantCulture);

    private static int Whole(double bpm) => TempoCounts.Whole(bpm);

    private static string SectionFigure(double bpm, bool drifts) =>
        drifts ? $"~{Whole(bpm)}" : Hundredths(bpm);

    /// <summary><c>2 tempos</c>, with how it was played: <c>2 tempos · drifts</c>.</summary>
    private static string Shape(TrackTempo tempo) =>
        Played(tempo) is { } played
            ? Join("tempo".ToQuantity(tempo.Tempos.Count), played)
            : "tempo".ToQuantity(tempo.Tempos.Count);

    private static string? Played(TrackTempo tempo) =>
        tempo switch
        {
            { Drifts: true } => "drifts",
            { PartDrifts: true } => "part drifts",
            _ => null,
        };

    /// <summary>The note's list, longest first: <c>155.00 for 163 bars, 139.16 for 19</c>.</summary>
    private static string SectionList(IReadOnlyList<SectionTempo> tempos) =>
        string.Join(
            ", ",
            tempos.Select(
                (section, index) =>
                    $"{SectionFigure(section.Bpm, section.Drifts)} for {(index is 0 ? "bar".ToQuantity(section.Bars) : section.Bars)}"
            )
        );

    /// <summary>The chip's hover: <c>155.00 for 163 bars · 139.16 for 19 bars</c>.</summary>
    private static string SectionHover(IReadOnlyList<SectionTempo> tempos) =>
        Join([
            .. tempos.Select(section =>
                $"{SectionFigure(section.Bpm, section.Drifts)} for {"bar".ToQuantity(section.Bars)}"
            ),
        ]);

    /// <summary>Where a partly drifting warp's loose stretch lies: <c>the first 40 bars drift</c>, <c>24 bars drift from 1:38</c>.</summary>
    private static string? Stretch(TrackTempo tempo) =>
        tempo.Warp?.Sections.Parts is { } parts
        && parts.FirstOrDefault(part => part.Kind is TempoPartKind.Drifting)
            is { Kind: TempoPartKind.Drifting } stretch
            ? parts[0] == stretch
                ? $"the first {stretch.Bars} bars drift"
                : $"{stretch.Bars} bars drift from {Clock(stretch.Start)}"
            : null;

    /// <summary>A steady warp's shape beyond its one tempo: its longest short part and any splices; null with neither.</summary>
    private static string? SteadyShape(TrackTempo tempo)
    {
        if (
            tempo
            is not { Source: TempoSource.Warp, Warp: { } warp, Drifts: false, PartDrifts: false }
        )
            return null;

        var parts = warp.Sections.Parts;
        var minor = parts
            .Select((part, index) => (Part: part, Index: index))
            .Where(placed => placed.Part is { Kind: TempoPartKind.Minor, Bars: >= MinorPartBars })
            .ToList();
        var splices = warp
            .Stable.Skip(1)
            .Where(stable => Math.Abs(stable.Bpm / warp.Bpm - 1) < SpliceWithin)
            .Select(stable => Hundredths(stable.Bpm))
            .ToList();

        List<string> said = [];

        if (minor is [_, ..])
        {
            var (longest, index) = minor.MaxBy(placed => placed.Part.Bars);
            said.Add(ShortPart(longest, index, parts.Count, warp.Bpm));

            if (minor.Count > 1)
                said.Add("more short part".ToQuantity(minor.Count - 1));
        }

        if (splices.Count > 0)
            said.Add($"splices at {splices.Humanize()}");

        return said.Count > 0 ? Join(["steady", .. said]) : null;
    }

    private static IEnumerable<TempoPart> Minor(IReadOnlyList<TempoPart> parts) =>
        parts.Where(part => part is { Kind: TempoPartKind.Minor, Bars: >= MinorPartBars });

    /// <summary><c>a 14-bar intro ramps up from ~151</c>, <c>a 4-bar outro slows to ~60</c>, <c>an 8-bar break at ~140</c>.</summary>
    private static string ShortPart(TempoPart part, int index, int count, double main)
    {
        // Minor parts run 4 to 15 bars, and only eight and eleven take "an".
        var article = part.Bars is 8 or 11 ? "an" : "a";
        var length = $"{part.Bars}-bar";
        var at = $"~{Whole(part.Bpm)}";

        return (Placement(index, count), part.Bpm < main) switch
        {
            ("intro", true) => $"{article} {length} intro ramps up from {at}",
            ("intro", false) => $"{article} {length} intro slows from {at}",
            ("outro", true) => $"{article} {length} outro slows to {at}",
            ("outro", false) => $"{article} {length} outro speeds up to {at}",
            _ => $"{article} {length} break at {at}",
        };
    }

    private static string Placement(int index, int count) =>
        index switch
        {
            0 => "intro",
            _ when index == count - 1 => "outro",
            _ => "break",
        };

    private static string Note(TrackTempo tempo) =>
        tempo switch
        {
            { Source: TempoSource.Typed } => string.Empty,
            { Tempos: { Count: > 1 } tempos } => Join(
                Shape(tempo),
                SectionList(tempos),
                Source(tempo)
            ),
            { Drifts: true, Range: var (low, high) } when Spread(low, high, tempo.Value) is "<1%" =>
                Join(Drift(tempo), "the hits sit off a straight grid", Source(tempo)),
            { Drifts: true } => Join(Drift(tempo), Source(tempo)),
            { PartDrifts: true } when Stretch(tempo) is { } stretch => Join(
                "part drifts",
                stretch,
                Source(tempo)
            ),
            { Off: { } off } => Join("off its tempo", OffBy(tempo, off), Source(tempo)),
            { Unconfirmed.Reason: TrueUpReason.Steps } => Join("steps in its grid", Source(tempo)),
            { Unconfirmed: not null } => Join("grid not confirmed", Source(tempo)),
            _ when SteadyShape(tempo) is { } shape => Join(shape, Source(tempo)),
            { Source: TempoSource.Reading, IsVouched: true } => Source(tempo),
            { Source: TempoSource.Reading } => Join(Source(tempo), WindowsDisagree(tempo)),
            { Source: TempoSource.Estimate } => Join(FromEstimate, "not read yet"),
            _ => Source(tempo),
        };

    /// <summary>The Tools card's short form of the note.</summary>
    private static string Brief(TrackTempo tempo) =>
        tempo switch
        {
            { Tempos.Count: > 1 } => Shape(tempo),
            { Drifts: true } => Drift(tempo),
            { PartDrifts: true } => "part drifts",
            { Off: not null } => "off its tempo",
            _ => Source(tempo),
        };

    /// <summary>The tempo chip: how many tempos first, then how it was played (ADR 0116).</summary>
    private static TempoFlag? Flag(TrackTempo tempo) =>
        tempo switch
        {
            { Tempos: { Count: > 1 } tempos } => new(
                Played(tempo) is { } played ? Join("tempos", played) : "tempos",
                Count: tempos.Count,
                Hover: SectionHover(tempos)
            ),
            { Drifts: true, Range: var (low, high) } => new(
                "drifts",
                Spread(low, high, tempo.Value),
                Hover: Drift(tempo)
            ),
            { Drifts: true } => new("drifts"),
            { PartDrifts: true } => new("part drifts", Hover: Stretch(tempo)),
            _ => null,
        };

    private static OffMark Mark(TrackTempo tempo) =>
        tempo.Off switch
        {
            { DriftMs: { } ms } when Math.Abs(ms) >= FilledAtMs => OffMark.Filled,
            { DriftMs: not null } => OffMark.Hollow,
            _ => OffMark.None,
        };

    /// <summary>How fast or slow the warp runs against the audio, for the Off its tempo list: <c>0.017 slow</c>.</summary>
    public static string? Runs(TrackTempo tempo) =>
        tempo.Off is { DriftMs: not null } off ? Offset(tempo.Measured, off.Bpm) : null;

    /// <summary>How far the grid has fallen by the end, for the Off its tempo list: <c>27 ms</c>.</summary>
    public static string? ByTheEnd(TrackTempo tempo) =>
        tempo.Off is { DriftMs: { } ms } ? $"{Math.Abs(ms):0} ms" : null;

    /// <summary>The song page's sentence naming the user's figure and what the audio holds; null where the warp is not the one questioned.</summary>
    private static string? Explanation(TrackTempo tempo) =>
        tempo switch
        {
            { Off: { DriftMs: { } ms } off } when Math.Abs(ms) >= FilledAtMs =>
                $"Your warp is typed at {Hundredths(tempo.Measured)}. The audio holds {Thousandths(off.Bpm)}, so its grid falls {Math.Abs(ms):0} ms {(ms < 0 ? "behind" : "ahead")} by the end.",
            { Off: { DriftMs: { } ms } off } =>
                $"Your warp is typed at {Hundredths(tempo.Measured)}. The audio holds {Thousandths(off.Bpm)}: {Math.Abs(ms):0} ms by the end, too little to hear.",
            { Off: { } off } =>
                $"Your warp is typed at {Hundredths(tempo.Measured)}. crateside reads {Hundredths(off.Bpm)}.",
            { Unconfirmed.Reason: TrueUpReason.Steps } =>
                "Your warp holds one tempo, but the beat shifts partway through. Add a warp marker in Live where it shifts.",
            { Unconfirmed: not null } =>
                "Too few transients to check your warp against. The figure is the one you typed; crateside can't vouch for it.",
            _ => null,
        };

    /// <summary>Up to three decimals with trailing zeros dropped: <c>125.017</c>, <c>98.002</c>, <c>125</c>.</summary>
    private static string Thousandths(double bpm) =>
        Math.Round(bpm, 3, MidpointRounding.AwayFromZero)
            .ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary><c>runs 0.012 fast · drifts 23 ms</c>, or what the reading says where only it disagrees.</summary>
    private static string OffBy(TrackTempo tempo, TempoOff off) =>
        off.DriftMs is { } ms
            ? Join($"runs {Offset(tempo.Measured, off.Bpm)}", $"drifts {Math.Abs(ms):0} ms")
            : $"crateside reads {Hundredths(off.Bpm)}";

    /// <summary>How far a warp sits from the tempo it should be at, to the thousandth, and which way: <c>0.012 fast</c>.</summary>
    public static string Offset(double warp, double should) =>
        Math.Abs(warp - should) switch
        {
            < 0.0005 => "<0.001",
            var off =>
                $"{off.ToString("0.000", CultureInfo.InvariantCulture)} {(warp > should ? "fast" : "slow")}",
        };

    /// <summary><c>drifts 110–112 · 2%</c>, or just <c>drifts</c> when there is no range to give.</summary>
    private static string Drift(TrackTempo tempo) =>
        tempo.Range is var (low, high)
            ? Join($"drifts {Span(low, high)}", Spread(low, high, tempo.Value))
            : "drifts";

    private static string Span(double low, double high) =>
        Bin(Edge(low, up: false), Edge(high, up: true));

    /// <summary>The range as a whole percentage of the figure shown: tenths would claim a precision the windows do not have.</summary>
    private static string Spread(double low, double high, double shown) =>
        Percent((high - low) / shown * 100);

    private static string Percent(double percent) =>
        percent < 1 ? "<1%" : $"{Math.Round(percent, MidpointRounding.AwayFromZero):0}%";

    private static string Source(TrackTempo tempo) =>
        tempo switch
        {
            { Source: TempoSource.Warp } => FromWarp,
            { Source: TempoSource.Reading, FoldedFrom: { } read } => Join(
                FromReading,
                $"{(tempo.Reading?.FoldedBpm > read ? "doubled" : "halved")} from {Hundredths(read)}"
            ),
            { Source: TempoSource.Reading } => FromReading,
            { Source: TempoSource.Estimate } => FromEstimate,
            _ => string.Empty,
        };

    /// <summary>Why a steady reading is not vouched: <c>windows disagree by ±0.03</c>.</summary>
    private static string WindowsDisagree(TrackTempo tempo) =>
        tempo.Windows is { Count: > 0 } windows
            ? $"windows disagree by ±{((windows.Max(window => window.Bpm) - windows.Min(window => window.Bpm)) / 2).ToString("0.00", CultureInfo.InvariantCulture)}"
            : "too few windows to vouch for the hundredth";

    private static string Join(params ReadOnlySpan<string> parts) => string.Join(" · ", parts);
}

/// <param name="IsApproximate">Drawn with the tilde at weight 400.</param>
/// <param name="IsEstimate">the ledger's, so also drawn at <c>--text-50</c>.</param>
/// <param name="Note">The song page's note, and the tooltip wherever the figure stands without one.</param>
/// <param name="Flag">The Tracks flag beside the title, where the tempo's shape earns one.</param>
/// <param name="Brief">The Tools card's short note.</param>
/// <param name="Mark">The pennant after the figure, for a warp crateside can true up.</param>
/// <param name="Explanation">The song page's sentence naming both figures, where the user's warp is the one questioned.</param>
public sealed record FormattedTempo(
    string Text,
    bool IsApproximate,
    bool IsEstimate,
    string Note,
    TempoFlag? Flag,
    string Brief,
    OffMark Mark = OffMark.None,
    string? Explanation = null
)
{
    /// <summary>What the clipboard gets: the figure as shown, without the tilde.</summary>
    public string Figure => Text.TrimStart('~');

    /// <summary>The figure up to a <c>.00</c> tail, which is drawn fainter after it.</summary>
    public string Head => Zeros.Length > 0 ? Text[..^Zeros.Length] : Text;

    /// <summary>A <c>.00</c> the figure ends in, drawn at 45% so a whole exact figure still reads as whole.</summary>
    public string Zeros => Text.EndsWith(".00", StringComparison.Ordinal) ? ".00" : string.Empty;

    /// <summary>The invisible <c>.00</c> that aligns a whole figure on the decimal point.</summary>
    public string Padding => Text.Contains('.') ? string.Empty : ".00";

    /// <summary>Said in the row once the figure is on the clipboard.</summary>
    public string Copied =>
        IsApproximate
            ? $"Copied {Figure}. The tempo drifts, so it's approximate."
            : $"Copied {Figure}";
}

/// <summary>How far off its tempo a warp is: filled from 10 ms by the end, hollow below, none where a reading alone disagrees.</summary>
public enum OffMark
{
    None,
    Hollow,
    Filled,
}

/// <summary>The Tracks tempo chip; the count before the words and the spread after them are set in mono.</summary>
/// <param name="Count">How many tempos, where there are two or more.</param>
public sealed record TempoFlag(
    string Words,
    string? Spread = null,
    int? Count = null,
    string? Hover = null
)
{
    /// <summary>The chip as one string: <c>2 tempos · drifts</c>, <c>drifts 5%</c>.</summary>
    public string Text =>
        string.Join(
            ' ',
            new[] { Count?.ToString(CultureInfo.InvariantCulture), Words, Spread }.OfType<string>()
        );
}

/// <summary>A figure's colour: the user's warp, their turn to warp, or neither (ADR 0116).</summary>
public enum FigureTone
{
    Warp,
    YourTurn,
    Dim,
}

/// <summary>One bracket under the tempo strip, in seconds from the file's start.</summary>
/// <param name="IsMinor">Under 16 bars, drawn dotted.</param>
public sealed record StripBracket(double Start, double End, string Label, bool IsMinor);

/// <summary>One of the evidence panel's lines under the headline: a source, its figure if it has one, and how it relates.</summary>
public sealed record SourceLine(
    string Label,
    FormattedTempo? Figure,
    string Comment,
    bool IsConflict
);
