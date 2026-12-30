using System.Collections.Concurrent;
using System.Diagnostics;
using AbleKit.Analysis;
using Crateside.Core.Loudness;
using Crateside.Core.Samples;
using Crateside.Core.Tempo;

namespace Crateside.Core.Warps;

/// <summary>
/// Writes a stem's sidecar: a sibling's finished warp (#54, ADR 0043–0045), an auto warp at the
/// measured BPM (#77, ADR 0047), or a clip with Warp off; each at its clip gain (ADR 0059).
/// </summary>
public sealed class SidecarWriter(
    IAudioDecoder decoder,
    ITransientDetector detector,
    WrittenWarps written,
    TransientOrigins origins,
    ClipGains? gains = null,
    DetectedTransients? detected = null
)
{
    /// <summary>Live writes one marker more than it shows, this many beats after the last.</summary>
    private const double HiddenMarkerBeats = 1.0 / 32;

    private const int MinTransientsToRefine = 32;

    private const double MaxDetune = 50;

    /// <summary>How far apart any two 30 s of the track may sit on an auto warp's grid, in ms; more and the stem gets Warp off.</summary>
    public const double AutoWarpHoldsWithinMs = 10;

    private const double HoldBlockSeconds = 30;
    private const int MinWindowsToHold = 6;

    private readonly ConcurrentDictionary<
        (string Reference, long Length, double Bpm, double? BeatSeconds),
        AutoWarpTiming
    > _timings = new();

    // The warp worker and the leveling pass both rewrite sidecars; neither may undo the other.
    private readonly Lock _writing = new();

    /// <summary>Whether any of these siblings holds a saved warp the user made, which <see cref="BorrowAsync"/> would lend.</summary>
    public bool HasWarpToLend(IReadOnlyList<string> authorities, IReadOnlyList<string> sameKind) =>
        SavedAmong(authorities.Concat(sameKind)) is not [];

    /// <param name="authorities">The target's siblings whose warp is the track's; see <see cref="WarpSiblings"/>.</param>
    /// <param name="sameKind">The target's siblings of its own kind, whose warp it takes first, since a vocal's may be shifted.</param>
    public async Task<WarpOutcome> BorrowAsync(
        string target,
        IReadOnlyList<string> authorities,
        IReadOnlyList<string> sameKind,
        CancellationToken ct = default
    ) => Settle(await PrepareBorrowAsync(target, authorities, sameKind, ct), target);

    /// <summary>As <see cref="BorrowAsync"/>, but over a warp the user saved too; only ever asked for by the user (#97).</summary>
    public async Task<WarpOutcome> ReplaceAsync(
        string target,
        IReadOnlyList<string> authorities,
        IReadOnlyList<string> sameKind,
        CancellationToken ct = default
    ) =>
        await PrepareBorrowAsync(target, authorities, sameKind, replacing: true, ct) switch
        {
            SidecarPlan.Ready(var sidecar) => Commit(sidecar, target, replacing: true),
            SidecarPlan.Refused(var outcome) => outcome,
            _ => throw new UnreachableException(),
        };

    /// <summary>Writes one marker at the grid's tempo, on the first beat the transients place, numbered from its downbeat.</summary>
    /// <param name="timingFrom">The stem the group's tempo and beat are read from, so every stem gets the same marker; the target when null.</param>
    public async Task<WarpOutcome> StartAsync(
        string target,
        IReadOnlyList<string> sameKind,
        AutoWarpGrid grid,
        string? timingFrom = null,
        CancellationToken ct = default
    ) => Settle(await PrepareAutoWarpAsync(target, sameKind, grid, timingFrom, ct), target);

    /// <summary>Writes a clip with Warp off over the whole file, for a stem that gets no auto warp (ADR 0059).</summary>
    public async Task<WarpOutcome> UnwarpAsync(
        string target,
        IReadOnlyList<string> sameKind,
        CancellationToken ct = default,
        string? because = null
    ) => Settle(await PrepareUnwarpedAsync(target, sameKind, ct, because), target);

    /// <summary>Works out the sidecar <see cref="BorrowAsync"/> would write, without writing it.</summary>
    public Task<SidecarPlan> PrepareBorrowAsync(
        string target,
        IReadOnlyList<string> authorities,
        IReadOnlyList<string> sameKind,
        CancellationToken ct = default
    ) => PrepareBorrowAsync(target, authorities, sameKind, replacing: false, ct);

    private async Task<SidecarPlan> PrepareBorrowAsync(
        string target,
        IReadOnlyList<string> authorities,
        IReadOnlyList<string> sameKind,
        bool replacing,
        CancellationToken ct
    )
    {
        try
        {
            var own = Own(target);

            if (!replacing && own is { IsUsers: true })
                return Refuse(new WarpOutcome.AlreadyWarped());

            var saved = SavedAmong(sameKind) is { Count: > 0 } ownKind
                ? ownKind
                : SavedAmong(authorities);

            if (saved is [])
                return Refuse(new WarpOutcome.NoWarpedSibling());

            if (saved.Skip(1).Any(sibling => !SameWarp(sibling.Analysis, saved[0].Analysis)))
                return Refuse(new WarpOutcome.SiblingsDisagree([.. saved.Select(s => s.Path)]));

            var (from, warp) = saved[0];

            if (
                !replacing
                && own is { Analysis: var held }
                && written.BorrowedFrom(target) is { } lentFrom
                && (Same(lentFrom, from) || !File.Exists(lentFrom))
                && SameWarp(held, warp)
            )
                return Refuse(new WarpOutcome.AlreadyWarped());

            if (await decoder.DecodeAsync(target, ct) is not { } audio)
                return Refuse(Undecodable(target));

            if (
                warp.Audio.HeadTable is not [.., var siblingFrames]
                || siblingFrames != audio.Frames
            )
                return Refuse(
                    new WarpOutcome.LengthsDiffer(
                        from,
                        warp.Audio.HeadTable is [.., var frames] ? frames : 0,
                        audio.Frames
                    )
                );

            return Prepare(
                target,
                sameKind,
                audio,
                from,
                await GainAsync(target, ct),
                analysis => (warp with { Audio = analysis }, null)
            );
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Refuse(new WarpOutcome.Failed(ex.Message));
        }
    }

    /// <summary>
    /// The sidecar that gives Live's own analysis of the target, kept whole, the song's saved clip and
    /// warp at 0 dB, as drums are (ADR 0133).
    /// </summary>
    public SidecarPlan PrepareOverAnalysis(string target, IReadOnlyList<string> authorities)
    {
        if (Own(target) is not { } own)
            return Refuse(new WarpOutcome.Failed("Live has not analyzed it"));

        if (own.IsUsers)
            return Refuse(new WarpOutcome.AlreadyWarped());

        var saved = SavedAmong(authorities);

        if (saved is [])
            return Refuse(new WarpOutcome.NoWarpedSibling());

        if (saved.Skip(1).Any(sibling => !SameWarp(sibling.Analysis, saved[0].Analysis)))
            return Refuse(new WarpOutcome.SiblingsDisagree([.. saved.Select(s => s.Path)]));

        var (from, warp) = saved[0];
        var frames = own.Analysis.Audio.HeadTable is [.., var live] ? live : 0;
        var theirs = warp.Audio.HeadTable is [.., var lent] ? lent : 0;

        if (frames != theirs)
            return Refuse(new WarpOutcome.LengthsDiffer(from, theirs, frames));

        var file = Colored(
            own.Analysis with
            {
                Clip = warp.Clip with { SampleVolume = 1 },
                Warp = warp.Warp,
                IsDefaultClipSaved = true,
            },
            target
        );

        return own.Analysis.IsDefaultClipSaved && SameWarp(own.Analysis, file)
            ? Refuse(new WarpOutcome.AlreadyWarped())
            : new SidecarPlan.Ready(new PreparedSidecar(target, file, from, null, target));
    }

    /// <summary>
    /// Works out the sidecar <see cref="StartAsync"/> would write, without writing it, over an auto warp that
    /// differs; Warp off instead when one tempo does not hold on the group's beats or no beat is placed.
    /// </summary>
    public async Task<SidecarPlan> PrepareAutoWarpAsync(
        string target,
        IReadOnlyList<string> sameKind,
        AutoWarpGrid grid,
        string? timingFrom = null,
        CancellationToken ct = default
    )
    {
        try
        {
            var own = Own(target);

            // A warp lent from a sibling stays even when its lender is gone; a Warp-off clip is replaced.
            if (own is { IsUsers: true } || written.Of(target) is { From: not null })
                return Refuse(new WarpOutcome.AlreadyWarped());

            if (await TimingAsync(timingFrom ?? target, grid, ct) is not { } timing)
                return Refuse(Undecodable(timingFrom ?? target));

            if (timing is not { WarpOffBecause: null, FirstBeat: { } firstBeat })
                return written.Of(target) is { IsAutoWarp: false }
                    ? Refuse(new WarpOutcome.AlreadyWarped())
                    : await UnwarpedAsync(
                        target,
                        sameKind,
                        timing.WarpOffBecause ?? "no beat to put a marker on",
                        grid.Bpm,
                        ct
                    );

            var bpm = timing.Bpm * grid.Factor;
            var marker = KeptBeat(firstBeat, grid.DownbeatSeconds, timing.Bpm, grid.Factor);
            var warp = AutoWarp(bpm, marker, grid.DownbeatSeconds);
            var autoWarp = WrittenAutoWarp.Of(grid, bpm, warp.Markers[0]);

            if (
                own is { IsAutoWarp: true, Analysis: { Clip.LoopStart: 0 } kept }
                && WarpEdit.SamePositions(kept.Warp.Markers, warp.Markers)
            )
                return Refuse(new WarpOutcome.AlreadyWarped());

            if (await decoder.DecodeAsync(target, ct) is not { } audio)
                return Refuse(Undecodable(target));

            return Prepare(
                target,
                sameKind,
                audio,
                null,
                await GainAsync(target, ct),
                analysis =>
                    (AutoWarp(warp, bpm, (double)audio.Frames / audio.SampleRate, analysis), bpm),
                autoWarp: autoWarp
            );
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Refuse(new WarpOutcome.Failed(ex.Message));
        }
    }

    /// <summary>Works out the sidecar <see cref="UnwarpAsync"/> would write, without writing it; over an auto warp, but never a lent warp or the user's.</summary>
    public async Task<SidecarPlan> PrepareUnwarpedAsync(
        string target,
        IReadOnlyList<string> sameKind,
        CancellationToken ct = default,
        string? because = null
    )
    {
        try
        {
            return Own(target) is { IsUsers: true } || written.Of(target) is { IsAutoWarp: false }
                ? Refuse(new WarpOutcome.AlreadyWarped())
                : await UnwarpedAsync(target, sameKind, because, null, ct);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Refuse(new WarpOutcome.Failed(ex.Message));
        }
    }

    private async Task<SidecarPlan> UnwarpedAsync(
        string target,
        IReadOnlyList<string> sameKind,
        string? warpOffBecause,
        double? bpm,
        CancellationToken ct
    ) =>
        await decoder.DecodeAsync(target, ct) is not { } audio
            ? Refuse(Undecodable(target))
            : Prepare(
                target,
                sameKind,
                audio,
                null,
                await GainAsync(target, ct),
                analysis =>
                    (Unwarped((double)audio.Frames / audio.SampleRate, analysis, bpm), null),
                warpOffBecause
            );

    /// <summary>
    /// Writes a prepared sidecar beside <paramref name="audioPath"/>, which may be where the target
    /// has been moved to since, and records it there; never over a warp the user saved.
    /// </summary>
    public WarpOutcome Commit(PreparedSidecar sidecar, string audioPath) =>
        Commit(sidecar, audioPath, replacing: false);

    private WarpOutcome Commit(PreparedSidecar sidecar, string audioPath, bool replacing)
    {
        try
        {
            lock (_writing)
            {
                if (!replacing && Own(audioPath) is { IsUsers: true })
                    return new WarpOutcome.AlreadyWarped();

                Colored(sidecar.File, audioPath).Write(StemFileName.AnalysisFor(audioPath));

                if (sidecar.From is { } lender)
                    written.RecordBorrowed(audioPath, lender);
                else if (sidecar.IsUnwarped)
                    written.RecordUnwarped(audioPath, sidecar.WarpOffBecause);
                else
                    written.RecordAutoWarp(audioPath, sidecar.AutoWarp);
            }

            var transients = sidecar.File.Audio.Transients;
            var transientsFrom = sidecar.TransientsFrom switch
            {
                null => null,
                var own when Same(own, sidecar.Target) => audioPath,
                var copied => copied,
            };

            if (transientsFrom is null)
                origins.RecordDetected(transients, audioPath, detector.Version);
            else if (!Same(transientsFrom, audioPath))
                origins.RecordCopied(transients, audioPath, transientsFrom);

            return sidecar switch
            {
                { From: { } from } => new WarpOutcome.Written(from, transientsFrom),
                { Bpm: { } bpm } => new WarpOutcome.Started(
                    bpm,
                    transientsFrom,
                    sidecar.File.Warp.Markers[0].Seconds
                ),
                { IsUnwarped: true } => new WarpOutcome.Unwarped(
                    transientsFrom,
                    sidecar.WarpOffBecause
                ),
                _ => throw new UnreachableException(),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new WarpOutcome.Failed(ex.Message);
        }
    }

    /// <summary>
    /// Gives a saved sidecar its stem's clip color, changing nothing else, even over a warp the user
    /// saved; one crateside wrote stays crateside's. True when it was rewritten (#130).
    /// </summary>
    public bool Recolor(string audioPath) =>
        ClipColors.For(audioPath) is { } color
        && Rewrite(audioPath, clip => clip.Color == color ? null : clip with { Color = color });

    /// <summary>As <see cref="Recolor"/>, for the clip gain, linear: 1 is 0 dB (ADR 0059).</summary>
    public bool Level(string audioPath, float gain) =>
        Rewrite(
            audioPath,
            clip =>
                ClipGains.IsOnTarget(clip.SampleVolume, gain)
                    ? null
                    : clip with
                    {
                        SampleVolume = gain,
                    }
        );

    /// <summary>
    /// Sets a saved clip's detune in cents (±50), unless Live's user set one: only a detune of 0 or
    /// <paramref name="writtenBefore"/>, crateside's own, is replaced. True when rewritten (ADR 0101).
    /// </summary>
    public bool Detune(string audioPath, double cents, double? writtenBefore = null) =>
        Rewrite(
            audioPath,
            clip =>
                (float)Math.Clamp(cents, -MaxDetune, MaxDetune) is var detune
                && !IsDetune(clip.PitchFine, detune)
                && (
                    clip.PitchFine is 0
                    || writtenBefore is { } ours && IsDetune(clip.PitchFine, ours)
                )
                    ? clip with
                    {
                        PitchFine = detune,
                    }
                    : null
        );

    private static bool IsDetune(double a, double b) => Math.Abs(a - b) < 0.005;

    /// <summary>
    /// Gives a saved clip with Warp off and fewer than 2 markers the pair Live writes, changing
    /// nothing else (ADR 0091). True when it was rewritten; <paramref name="bpm"/> spaces the pair.
    /// </summary>
    public bool GiveWarpOffMarkers(string audioPath, double? bpm) =>
        RewriteFile(
            audioPath,
            analysis =>
                analysis is { Warp: { IsWarped: false, Markers.Count: < 2 } warp }
                    ? analysis with
                    {
                        Warp = warp with
                        {
                            Markers =
                            [
                                .. (
                                    bpm is { } tempo
                                        ? Warp.Off(ClipStart(analysis), tempo)
                                        : Warp.Off(ClipStart(analysis))
                                ).Markers,
                            ],
                        },
                    }
                    : null
        );

    /// <summary>With Warp off the clip's positions are seconds of audio.</summary>
    private static double ClipStart(AnalysisFile analysis) =>
        analysis.DefaultClip is { Start: >= 0 and var start } ? start : 0;

    private bool Rewrite(string audioPath, Func<Clip, Clip?> change) =>
        RewriteFile(
            audioPath,
            analysis => change(analysis.Clip) is { } clip ? analysis with { Clip = clip } : null
        );

    /// <param name="change">The file to write, or null when the saved one needs nothing.</param>
    private bool RewriteFile(string audioPath, Func<AnalysisFile, AnalysisFile?> change)
    {
        var path = StemFileName.AnalysisFor(audioPath);

        try
        {
            lock (_writing)
            {
                if (
                    !AnalysisFile.TryRead(path, out var analysis)
                    || analysis is not { IsDefaultClipSaved: true }
                    || change(analysis) is not { } changed
                )
                    return false;

                var ours = written.Of(audioPath);

                changed.Write(path);

                if (ours is not null)
                    written.Rerecord(audioPath, ours);

                return true;
            }
        }
        // The writer refuses a saved clip without its marker pair; GiveWarpOffMarkers is what repairs one.
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or InvalidDataException
                        or InvalidOperationException
            )
        {
            return false;
        }
    }

    private static AnalysisFile Colored(AnalysisFile file, string audioPath) =>
        ClipColors.For(audioPath) is { } color && file.Clip.Color != color
            ? file with
            {
                Clip = file.Clip with { Color = color },
            }
            : file;

    private async Task<float?> GainAsync(string target, CancellationToken ct) =>
        gains is null ? null : await gains.MeasureAsync(target, ct) ?? 1;

    private WarpOutcome Settle(SidecarPlan plan, string target) =>
        plan switch
        {
            SidecarPlan.Ready(var sidecar) => Commit(sidecar, target),
            SidecarPlan.Refused(var outcome) => outcome,
            _ => throw new UnreachableException(),
        };

    /// <summary>A halved tempo keeps every other beat, or every fourth: the first beat that is a kept one when the downbeat is sure, else the first beat itself (#265).</summary>
    private static double KeptBeat(double first, double? downbeat, double readBpm, double factor)
    {
        if (factor >= 1 || downbeat is not { } bar)
            return first;

        var kept = (long)Math.Round(1 / factor);
        var readBeat = 60 / readBpm;
        var index = (long)Math.Round((first - bar) / readBeat);
        var skipped = (kept - index % kept) % kept;

        return first + skipped * readBeat;
    }

    /// <summary>
    /// One marker on the first beat (#72), numbered within its bar from the downbeat when there is one,
    /// else as a downbeat, with bar lines on every fourth beat from 0 (ADR 0054).
    /// </summary>
    private static Warp AutoWarp(double bpm, double markerSeconds, double? downbeatSeconds)
    {
        var beatSeconds = 60 / bpm;
        var markerBeat = downbeatSeconds is { } downbeat
            ? AutoWarpGrid.BeatInBar(markerSeconds, downbeat, bpm)
            : 0;

        return new Warp
        {
            Markers =
            [
                new(markerSeconds, markerBeat),
                new(
                    markerSeconds + HiddenMarkerBeats * beatSeconds,
                    markerBeat + HiddenMarkerBeats
                ),
            ],
        };
    }

    /// <summary>
    /// The auto warp laid out as Live saves one: the clip from beat 0, the bar line at or before the
    /// marker even when that is before the audio, to the end of the audio, looping off.
    /// </summary>
    private static AnalysisFile AutoWarp(Warp warp, double bpm, double seconds, AudioAnalysis audio)
    {
        var marker = warp.Markers[0];
        var end = marker.Beat + (seconds - marker.Seconds) * bpm / 60;

        return new AnalysisFile
        {
            Audio = audio,
            Warp = warp,
            Clip = new Clip
            {
                LoopEnd = end,
                HiddenLoopEnd = end,
                OutMarker = end,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        };
    }

    /// <summary>
    /// A clip over the whole file with Warp off, which Live applies, gain and color, then warps as a
    /// sample never warped; it ignores a warped clip with no markers whole, and crashes on a Warp-off
    /// one without the marker pair Live writes (ADR 0059, ADR 0091).
    /// </summary>
    private static AnalysisFile Unwarped(double seconds, AudioAnalysis audio, double? bpm) =>
        new()
        {
            Audio = audio,
            Warp = bpm is { } tempo ? Warp.Off(0, tempo) : Warp.Off(0),
            Clip = new Clip
            {
                LoopEnd = seconds,
                HiddenLoopEnd = seconds,
                OutMarker = seconds,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        };

    /// <summary>The tempo and first beat one stem gives a whole group, so their warps match and Live can adjust them together.</summary>
    private async Task<AutoWarpTiming?> TimingAsync(
        string reference,
        AutoWarpGrid grid,
        CancellationToken ct
    )
    {
        var key = (reference, new FileInfo(reference).Length, grid.ReadBpm, grid.BeatSeconds);

        if (_timings.TryGetValue(key, out var kept))
            return kept;

        if (await decoder.DecodeAsync(reference, ct) is not { } audio)
            return null;

        var (_, transients) = TransientsFor(
            reference,
            Own(reference)?.Analysis,
            [],
            audio,
            key.Length
        );
        var tempo = Refined(grid.ReadBpm, transients, audio.SampleRate);

        return _timings[key] = new AutoWarpTiming(
            tempo,
            GridCheck.FirstBeat(transients, audio.SampleRate, tempo, grid.BeatSeconds),
            WhyNotHeld(GridCheck.Against(GridCheck.Strongest(transients, audio.SampleRate), tempo))
        );
    }

    /// <param name="WarpOffBecause">Null when one tempo keeps the stronger transients on its grid through the whole track, else why not.</param>
    private sealed record AutoWarpTiming(double Bpm, double? FirstBeat, string? WarpOffBecause);

    internal static bool Holds(GridReport report) => WhyNotHeld(report) is null;

    private static string? WhyNotHeld(GridReport report) =>
        report switch
        {
            { Windows.Count: < MinWindowsToHold } => "too few clear transients to hold a tempo",
            { Steps.Count: > 0 } => "the tempo steps part-way",
            _ when report.OffsetsPer(HoldBlockSeconds).ToArray() is { Length: > 0 } blocks
                    && blocks.Max() - blocks.Min() is var spread
                    && spread > AutoWarpHoldsWithinMs => $"one tempo misses by {spread:0} ms",
            _ when report.OffsetsPer(HoldBlockSeconds).Any() => null,
            _ => "no transients to hold a tempo",
        };

    /// <summary>The tempo within a hair of the reading that the stem's stronger transients fit best, or the reading when there are too few to say (ADR 0050).</summary>
    internal static double Refined(
        double bpm,
        IReadOnlyList<Transient> transients,
        int sampleRate
    ) =>
        GridCheck.Strongest(transients, sampleRate) is { Length: >= MinTransientsToRefine } times
            ? GridCheck.Refine(times, bpm)
            : bpm;

    /// <summary>The sidecar with the target's own waveform and the best transients it can have.</summary>
    private SidecarPlan.Ready Prepare(
        string target,
        IReadOnlyList<string> sameKind,
        DecodedAudio audio,
        string? from,
        float? gain,
        Func<AudioAnalysis, (AnalysisFile File, double? Bpm)> sidecar,
        string? warpOffBecause = null,
        WrittenAutoWarp? autoWarp = null
    )
    {
        var size = new FileInfo(target).Length;
        var (transientsFrom, transients) = TransientsFor(
            target,
            Own(target)?.Analysis,
            sameKind,
            audio,
            size
        );
        var analysis = AudioAnalysis.FromSamples(
            audio.Samples,
            audio.ChannelCount,
            transients,
            size
        );

        var (file, bpm) = sidecar(analysis);

        if (gain is { } level)
            file = file with { Clip = file.Clip with { SampleVolume = level } };

        return new SidecarPlan.Ready(
            new PreparedSidecar(target, file, from, bpm, transientsFrom)
            {
                WarpOffBecause = warpOffBecause,
                AutoWarp = autoWarp,
            }
        );
    }

    private OwnSidecar? Own(string target) =>
        AnalysisFile.TryRead(StemFileName.AnalysisFor(target), out var analysis)
            ? new OwnSidecar(
                analysis,
                analysis.IsDefaultClipSaved && !written.IsCratesides(target),
                written.IsAutoWarp(target)
            )
            : null;

    /// <summary>The siblings with a saved warp the user made: never one crateside wrote, a copy or an auto warp.</summary>
    private List<(string Path, AnalysisFile Analysis)> SavedAmong(IEnumerable<string> siblings) =>
        [
            .. siblings
                .Where(path => !written.IsCratesides(path) || written.IsOrphanedLoan(path))
                .Select(path => (Path: path, Analysis: ReadSaved(path)))
                .Where(sibling => sibling.Analysis is not null)
                .Select(sibling => (sibling.Path, sibling.Analysis!)),
        ];

    /// <summary>The sibling's analysis when its default clip is saved, which Live needs to apply a warp.</summary>
    private static AnalysisFile? ReadSaved(string audioPath) =>
        AnalysisFile.TryRead(StemFileName.AnalysisFor(audioPath), out var analysis)
        && analysis.IsDefaultClipSaved
            ? analysis
            : null;

    /// <summary>Live's transients from the target's own analysis or a same-kind sibling's, else crateside's (ADR 0044).</summary>
    private (string? From, IReadOnlyList<Transient> Transients) TransientsFor(
        string target,
        AnalysisFile? own,
        IReadOnlyList<string> sameKind,
        DecodedAudio audio,
        long size
    )
    {
        if (own is not null && LiveTransients(own, target, size, audio.Frames) is { } live)
            return (target, live);

        foreach (var path in sameKind)
        {
            if (LiveTransients(path, audio.Frames) is { } copied)
                return (path, copied);
        }

        return (null, detected?.Of(target, audio, detector) ?? detector.Detect(audio));
    }

    private IReadOnlyList<Transient>? LiveTransients(string audioPath, int frames)
    {
        try
        {
            return AnalysisFile.TryRead(StemFileName.AnalysisFor(audioPath), out var analysis)
                ? LiveTransients(analysis, audioPath, new FileInfo(audioPath).Length, frames)
                : null;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The transients Live detected, when the analysis describes audio of this size and length and
    /// crateside did not write them.
    /// </summary>
    private IReadOnlyList<Transient>? LiveTransients(
        AnalysisFile analysis,
        string audioPath,
        long size,
        int frames
    ) =>
        analysis.Audio
            is { Transients: { Count: > 0 } transients, HeadTable: [.., var analyzed] } audio
        && audio.OriginalFileSize == size
        && analyzed == frames
        && origins.Of(transients, audioPath) is null
            ? transients
            : null;

    private static bool SameWarp(AnalysisFile left, AnalysisFile right) =>
        left.DefaultClip == right.DefaultClip
        && WarpEdit.SamePositions(left.Warp.Markers, right.Warp.Markers);

    private static bool Same(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            StringComparison.OrdinalIgnoreCase
        );

    private static SidecarPlan.Refused Refuse(WarpOutcome outcome) => new(outcome);

    private static WarpOutcome.Failed Undecodable(string target) =>
        new($"ffmpeg could not decode {Path.GetFileName(target)}");

    /// <param name="IsUsers">A saved default clip crateside did not write: the user's warp, never replaced.</param>
    private sealed record OwnSidecar(AnalysisFile Analysis, bool IsUsers, bool IsAutoWarp);
}

public abstract record WarpOutcome
{
    private WarpOutcome() { }

    /// <param name="TransientsFrom">The file whose Live-detected transients were used, or null if crateside detected them.</param>
    public sealed record Written(string From, string? TransientsFrom) : WarpOutcome;

    /// <param name="TransientsFrom">As for <see cref="Written"/>.</param>
    /// <param name="MarkerSeconds">Where in the file the marker sits.</param>
    public sealed record Started(double Bpm, string? TransientsFrom, double MarkerSeconds)
        : WarpOutcome;

    /// <param name="TransientsFrom">As for <see cref="Written"/>.</param>
    public sealed record Unwarped(string? TransientsFrom, string? Because = null) : WarpOutcome;

    /// <summary>The target holds the user's warp, never replaced (ADR 0037), or already an auto warp.</summary>
    public sealed record AlreadyWarped : WarpOutcome;

    public sealed record NoWarpedSibling : WarpOutcome;

    /// <summary>Two stems it could take a warp from hold different ones, which is the user's to settle (#54).</summary>
    public sealed record SiblingsDisagree(IReadOnlyList<string> Siblings) : WarpOutcome;

    /// <param name="SiblingFrames">The sibling's length in sample frames when Live analyzed it.</param>
    public sealed record LengthsDiffer(string Sibling, int SiblingFrames, int TargetFrames)
        : WarpOutcome;

    public sealed record Failed(string Error) : WarpOutcome;
}

/// <summary>A sidecar worked out and ready to write, or why there is none.</summary>
public abstract record SidecarPlan
{
    private SidecarPlan() { }

    public sealed record Ready(PreparedSidecar Sidecar) : SidecarPlan;

    public sealed record Refused(WarpOutcome Outcome) : SidecarPlan;
}

/// <param name="Target">The audio file it was worked out for.</param>
/// <param name="From">The sibling whose warp it carries, or null for an auto warp.</param>
/// <param name="Bpm">An auto warp's tempo; null for a borrowed warp.</param>
/// <param name="TransientsFrom">The file whose Live-detected transients it carries, or null if crateside detected them.</param>
public sealed record PreparedSidecar(
    string Target,
    AnalysisFile File,
    string? From,
    double? Bpm,
    string? TransientsFrom
)
{
    /// <summary>Why a clip with Warp off was written instead of an auto warp, where an auto warp was tried.</summary>
    public string? WarpOffBecause { get; init; }

    /// <summary>An auto warp's grid and why its marker got its beat, recorded when it is written (#176).</summary>
    public WrittenAutoWarp? AutoWarp { get; init; }

    /// <summary>The beat of the clip start a source swap carried, saved over the auto warp once it is written (ADR 0126).</summary>
    public double? CarriedClipStart { get; init; }

    public bool IsUnwarped => !File.Warp.IsWarped;
}
