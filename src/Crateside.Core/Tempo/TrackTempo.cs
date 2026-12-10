using Crateside.Core.Ableton;
using Crateside.Core.Beats;

namespace Crateside.Core.Tempo;

/// <summary>A BPM as crateside shows it: the value, where it came from, and the figures behind it (ADR 0049, 0050).</summary>
public sealed record TrackTempo
{
    /// <summary>The reading's window spread, in percent, at or under which it is good to the hundredth.</summary>
    public const double VouchedSpread = 0.02;

    /// <summary>How far a tight reading may sit from a warp before the warp is called off its tempo.</summary>
    public const double ReadingDisagreesAt = 0.01;

    // Beyond this the reading is a different octave or tempo, not a hair off.
    private const double SameTempoWithin = 0.5;

    public required TempoSource Source { get; init; }

    /// <summary>The tempo as its source gives it, shifted if the track is.</summary>
    public required double Value { get; init; }

    public WarpTempo? Warp { get; init; }

    public BeatReading? Reading { get; init; }

    /// <summary>An auto warp was written from this reading, so it passed the gate the auto warp uses (ADR 0049).</summary>
    public bool IsAutoWarped { get; init; }

    /// <summary>The ledger's estimate.</summary>
    public double? Estimate { get; init; }

    /// <summary>The source's own figure, before any shift.</summary>
    public double Measured =>
        this switch
        {
            { Source: TempoSource.Warp, Warp: { } warp } => warp.Bpm,
            { Source: TempoSource.Reading, Reading.Bpm: { } read } => read,
            { Source: TempoSource.Estimate, Estimate: { } estimate } => estimate,
            _ => Value,
        };

    /// <summary>Played without a click: under half the warp's bars straight, or a reading that drifts (ADR 0116).</summary>
    public bool Drifts =>
        this
            is { Source: TempoSource.Warp, Warp.Sections.Playing: Playing.Drifts }
                or { Source: TempoSource.Reading, Reading.Drifts: true };

    /// <summary>A steady warp with one stretch of 16 bars or more that drifts.</summary>
    public bool PartDrifts =>
        this is { Source: TempoSource.Warp, Warp.Sections.Playing: Playing.PartDrifts };

    /// <summary>The tempos a warp's sections hold, longest first; empty for one tempo, or for anything but a warp.</summary>
    public IReadOnlyList<SectionTempo> Tempos =>
        this is { Source: TempoSource.Warp, Warp.Sections.Tempos: { Count: > 1 } tempos }
            ? tempos
            : [];

    /// <summary>Known to the hundredth: a steady warp whose grid holds against the audio, any other warp that holds, a typed figure, or a reading whose windows agree tightly or that an auto warp was made from.</summary>
    public bool IsVouched =>
        !Drifts
        && this switch
        {
            { Source: TempoSource.Warp, Warp: { Shape: TempoShape.Steady, Grid: var grid } } => grid
                is { Holds: true },
            { Source: TempoSource.Warp or TempoSource.Typed } => true,
            { Source: TempoSource.Reading, IsAutoWarped: true } => true,
            { Source: TempoSource.Reading, Reading.Drift: <= VouchedSpread } => true,
            _ => false,
        };

    /// <summary>A steady warp that sits off the tempo the audio holds, and the tempo it should be at (#96).</summary>
    public TempoOff? Off =>
        this switch
        {
            {
                Source: TempoSource.Warp,
                Warp: { Shape: TempoShape.Steady, Grid: { TrueBpm: { } bpm } grid }
            } => new(bpm, grid.DriftMs),
            {
                Source: TempoSource.Warp,
                Warp: { Shape: TempoShape.Steady, Grid.Holds: true, Bpm: var warp },
                Reading: { Bpm: { } read, Drift: <= VouchedSpread }
            } when Math.Abs(read - warp) is >= ReadingDisagreesAt and < SameTempoWithin => new(
                read,
                null
            ),
            _ => null,
        };

    /// <summary>A steady warp the audio gives no verdict on: a step in its grid, too few transients, or no tempo that holds.</summary>
    public WarpGrid? Unconfirmed =>
        this is { Source: TempoSource.Warp, Warp: { Shape: TempoShape.Steady, Grid: { } grid } }
        && grid is { Holds: false, TrueBpm: null }
            ? grid
            : null;

    /// <summary>The source's windows in the octave of <see cref="Value"/>: a warp's four bars, a reading's 30 s, less its off-tempo ones;
    /// none from a reading whose windows, so folded, do not span its figure.</summary>
    public IReadOnlyList<TempoWindow> Windows =>
        this switch
        {
            { Source: TempoSource.Warp, Warp.Windows: var windows } => windows,
            { Source: TempoSource.Reading, Reading.Windows: var windows } => Folded(
                BeatReading.Steady(windows)
            ),
            _ => [],
        };

    /// <summary>How far a drifting tempo wanders: a warp's 4-bar windows from the 5th to the 95th
    /// percentile, so an ending doesn't count; a reading's slowest to fastest window.</summary>
    public TempoRange? Range =>
        (Drifts, Windows, Warp) switch
        {
            (false, _, _) => null,
            (true, { Count: > 0 } windows, _) when Source is TempoSource.Warp => new TempoRange(
                Percentile(windows, 0.05),
                Percentile(windows, 0.95)
            ),
            (true, { Count: > 0 } windows, _) => new TempoRange(
                windows.Min(window => window.Bpm),
                windows.Max(window => window.Bpm)
            ),
            (true, _, { Low: var low, High: var high }) when Source is TempoSource.Warp =>
                new TempoRange(low, high),
            _ => null,
        };

    /// <summary>The headline tempo: the warp, else crateside's reading, else the ledger's estimate; null with none of them.</summary>
    public static TrackTempo? Of(WarpTempo? warp, BeatReading? reading, double? estimate) =>
        (warp, reading, estimate) switch
        {
            ({ } held, _, _) => new()
            {
                Source = TempoSource.Warp,
                Value = held.Bpm,
                Warp = held,
                Reading = reading,
                Estimate = estimate,
            },
            (null, { Bpm: > 0, FoldedBpm: { } read }, _) => new()
            {
                Source = TempoSource.Reading,
                Value = read,
                Reading = reading,
                Estimate = estimate,
            },
            (null, _, > 0 and var guess) => new()
            {
                Source = TempoSource.Estimate,
                Value = guess,
                Reading = reading,
                Estimate = guess,
            },
            _ => null,
        };

    public static TrackTempo Typed(double bpm) => new() { Source = TempoSource.Typed, Value = bpm };

    /// <summary>The tempo an auto warp is read and refined at, as the filter read it, before any fold; null when the reading drifts or there is none (ADR 0048).</summary>
    public static double? AutoWarpBpm(BeatReading? reading) =>
        Of(null, reading, null)
            is { Source: TempoSource.Reading, Drifts: false, Reading.SettledBpm: { } bpm }
            ? bpm
            : null;

    /// <summary>The reading as the filter read it, where the headline is that reading folded into the range (#265).</summary>
    public double? FoldedFrom =>
        this is { Source: TempoSource.Reading, Reading: { SettledBpm: { } read, FoldedBpm: { } folded } }
        && folded != read
            ? read
            : null;

    /// <summary>This tempo as one source alone would give it, for showing the sources side by side; null when that source has nothing.</summary>
    public TrackTempo? From(TempoSource source) =>
        source switch
        {
            _ when source == Source => this,
            TempoSource.Warp => Warp is null ? null : Of(Warp, Reading, null),
            TempoSource.Reading => Of(
                null,
                Reading is { } read ? read with { Fold = TempoFold.None } : null,
                null
            ),
            TempoSource.Estimate => Of(null, null, Estimate),
            _ => null,
        };

    public TrackTempo AsAutoWarped(bool autoWarped) => this with { IsAutoWarped = autoWarped };

    /// <summary>The same tempo shifted by <paramref name="semitones"/> without warping, as Re-Pitch plays it.</summary>
    public TrackTempo Shifted(int semitones) =>
        this with
        {
            Value = Pairing.RePitch.ArrangementBpm(Value, semitones),
        };

    /// <summary>Linear between the two nearest windows, as a spreadsheet's PERCENTILE.</summary>
    private static double Percentile(IReadOnlyList<TempoWindow> windows, double fraction)
    {
        var sorted = windows.Select(window => window.Bpm).Order().ToArray();
        var position = fraction * (sorted.Length - 1);
        var below = (int)Math.Floor(position);
        var above = Math.Min(below + 1, sorted.Length - 1);

        return sorted[below] + (sorted[above] - sorted[below]) * (position - below);
    }

    private TempoWindow[] Folded(IReadOnlyList<(int Index, double Bpm)> windows)
    {
        if (windows.Count is 0)
            return [];

        var median = windows.Select(window => window.Bpm).Order().ElementAt(windows.Count / 2);
        var octave = Math.Pow(2, Math.Round(Math.Log2(Value / median)));

        TempoWindow[] folded =
        [
            .. windows.Select(window => new TempoWindow(
                window.Index * BeatReading.WindowSeconds,
                (window.Index + 1) * BeatReading.WindowSeconds,
                window.Bpm * octave
            )),
        ];

        // The majority windows can hold another tempo than the whole file's figure, not an
        // octave of it (Bohemian Rhapsody: ~71 against 206): their range would qualify a figure
        // it does not contain, so there are none to give (#264).
        return
            Value >= folded.Min(window => window.Bpm) && Value <= folded.Max(window => window.Bpm)
            ? folded
            : [];
    }
}

/// <summary>A warp that is off its tempo, and by how much.</summary>
/// <param name="Bpm">The tempo the warp should be at.</param>
/// <param name="DriftMs">What the warp drifts over the track, positive when it runs fast; null where a reading, not the grid, says so.</param>
public sealed record TempoOff(double Bpm, double? DriftMs);

public enum TempoSource
{
    /// <summary>The user's warp, the instrumental's where there is one (ADR 0038).</summary>
    Warp,

    /// <summary>crateside's whole-file beatdetect reading of the upload's source, else of its instrumental.</summary>
    Reading,

    /// <summary>The ledger's estimate, shown only while there is neither of the others.</summary>
    Estimate,

    /// <summary>A figure the user typed into Tools.</summary>
    Typed,
}

public readonly record struct TempoRange(double Low, double High);
