using System.Diagnostics;
using System.Globalization;
using Crateside.Core.KeyDetection;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Warps;

namespace Crateside.Core.Tuning;

/// <summary>
/// Reads each track's tuning, again when keydetect's pinned build changes, over stretches of its instrumental stem, and gives every saved
/// default clip of the track the detune that brings it to A = 440 (ADR 0101).
/// </summary>
public sealed class TuningPass(
    IDetectorSet detectors,
    SidecarWriter writer,
    TuningStore store,
    TimeProvider clock,
    StageNotes? notes = null
)
{
    private const int Stretches = 5;
    private const double StretchSeconds = 30;

    private readonly HashSet<string> _unread = [with(StringComparer.Ordinal)];

    /// <summary>Decides every track not yet decided and writes what is decided; the tracks written to.</summary>
    public async Task<IReadOnlyList<string>> RunAsync(
        IReadOnlyList<TuningTrack> tracks,
        CancellationToken ct
    )
    {
        List<string> written = [];

        foreach (var track in tracks)
        {
            ct.ThrowIfCancellationRequested();

            if (await SettleAsync(track, ct))
                written.Add(track.Song);
        }

        return written;
    }

    /// <summary>Writes the correction of a review-list track the user accepted; the pass lays it into the clips.</summary>
    public bool Accept(string trackKey)
    {
        if (store.Of(trackKey) is not { State: TuningState.Review, Median: { } median } entry)
            return false;

        store.Save(
            trackKey,
            entry with
            {
                State = TuningState.Written,
                Correction = Math.Clamp(-median, -50, 50),
                At = clock.GetUtcNow(),
                ByHand = true,
            }
        );

        return true;
    }

    /// <summary>Takes the detune out of the clips it wrote and leaves the track alone from now on.</summary>
    public bool PutBack(string trackKey)
    {
        if (store.Of(trackKey) is not { } entry)
            return false;

        var kept = entry
            .Written.Where(sample => !writer.Detune(sample.Key, 0, writtenBefore: sample.Value))
            .ToDictionary();

        store.Save(
            trackKey,
            entry with
            {
                State = TuningState.LeftAlone,
                Written = kept,
                At = clock.GetUtcNow(),
            }
        );

        return true;
    }

    internal async Task<bool> SettleAsync(TuningTrack track, CancellationToken ct)
    {
        var build = await detectors.KeydetectSha256Async(ct);
        var entry = store.Of(track.TrackKey) switch
        {
            null => await DecideAsync(track, build, ct) is { } decided
                ? Save(track.TrackKey, decided)
                : null,
            { Build: null } held when build is not null => Save(
                track.TrackKey,
                held with
                {
                    Build = build,
                }
            ),
            { Build: { } read } held
                when build is not null && !read.Equals(build, StringComparison.OrdinalIgnoreCase) =>
                await DecideAgainAsync(track, held, build, ct),
            var held => held,
        };

        return entry is { State: TuningState.Written } && WriteTo(track, entry);
    }

    private TuningEntry Save(string trackKey, TuningEntry entry)
    {
        store.Save(trackKey, entry);

        return entry;
    }

    /// <summary>Decides a track again on a new keydetect build, taking back what the old decision wrote where it no longer holds (ADR 0108).</summary>
    private async Task<TuningEntry> DecideAgainAsync(
        TuningTrack track,
        TuningEntry earlier,
        string build,
        CancellationToken ct
    )
    {
        if (earlier is { ByHand: true } or { State: TuningState.LeftAlone })
            return earlier;

        if (await DecideAsync(track, build, ct) is not { } fresh)
            return earlier;

        var written = earlier.Written.ToDictionary();

        foreach (var (sample, value) in earlier.Written)
            if (fresh is { State: TuningState.Written, Correction: { } correction })
            {
                if (writer.Detune(sample, correction, writtenBefore: value))
                    written[sample] = correction;
            }
            else if (writer.Detune(sample, 0, writtenBefore: value))
                written.Remove(sample);

        var again = fresh with { Written = written };

        if (Describe(earlier) != Describe(again))
            notes?.Record(
                track.TrackKey,
                "Detune",
                $"Detune decided again on the new keydetect build: {Describe(earlier)} → {Describe(again)}"
            );

        return Save(track.TrackKey, again);
    }

    private static string Describe(TuningEntry entry) =>
        entry switch
        {
            { State: TuningState.Written, Correction: { } correction } => string.Create(
                CultureInfo.InvariantCulture,
                $"{correction:+0.#;−0.#} ¢"
            ),
            { State: TuningState.Review, Why: { } why } => $"for review ({why})",
            { State: TuningState.Review } => "for review",
            { State: TuningState.InTune } => "in tune",
            _ => "left alone",
        };

    private async Task<TuningEntry?> DecideAsync(
        TuningTrack track,
        string? build,
        CancellationToken ct
    )
    {
        if (_unread.Contains(track.TrackKey) || track.ReadFrom is not { } audio)
            return null;

        var readings = await ReadAsync(audio, track.Duration, ct);

        if (readings.Count < TuningVerdict.SteadyReadings)
        {
            _unread.Add(track.TrackKey);

            return null;
        }

        var entry = TuningVerdict.Of(readings) switch
        {
            TuningVerdict.Write(var median, var correction) => Entry(
                TuningState.Written,
                median,
                correction
            ),
            TuningVerdict.Review(var median, var why) => Entry(
                TuningState.Review,
                median,
                why: why
            ),
            TuningVerdict.InTune(var median) => Entry(TuningState.InTune, median),
            _ => throw new UnreachableException(),
        };

        return entry;

        TuningEntry Entry(
            TuningState state,
            double? median,
            double? correction = null,
            string? why = null
        ) =>
            new()
            {
                State = state,
                Song = track.Song,
                Median = median,
                Readings = readings,
                Correction = correction,
                Why = why,
                At = clock.GetUtcNow(),
                Build = build,
            };
    }

    private async Task<IReadOnlyList<double>> ReadAsync(
        string audio,
        TimeSpan? duration,
        CancellationToken ct
    )
    {
        var stretches = Math.Min(Stretches, (int)((duration?.TotalSeconds ?? 0) / StretchSeconds));
        List<double> readings = [];

        for (var i = 0; i < stretches; i++)
        {
            var middle = duration!.Value.TotalSeconds * (i + 0.5) / stretches;
            var start = Math.Max(0, middle - StretchSeconds / 2);
            var window = new RunWindow(start, start + StretchSeconds, null, null);

            if (
                await detectors.ReadKeydetectAsync(audio, window, ct) is KeydetectReading.Read
                {
                    TuningCents: { } cents
                }
            )
                readings.Add(cents);
        }

        return readings;
    }

    private bool WriteTo(TuningTrack track, TuningEntry entry)
    {
        if (entry.Correction is not { } correction)
            return false;

        var written = entry.Written.ToDictionary();

        foreach (var sample in track.Samples.Where(sample => !written.ContainsKey(sample)))
            if (writer.Detune(sample, correction))
                written[sample] = correction;

        if (written.Count == entry.Written.Count)
            return false;

        store.Save(track.TrackKey, entry with { Written = written });

        if (entry.Written.Count is 0)
            notes?.Record(
                track.TrackKey,
                "Detune",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Detuned {correction:+0.#;−0.#} ¢ (readings {string.Join(", ", entry.Readings.Select(reading => reading.ToString("+0.#;−0.#", CultureInfo.InvariantCulture)))})"
                )
            );

        return true;
    }
}
