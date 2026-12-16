using AbleKit.Analysis;
using Crateside.Core.Beats;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

public sealed class SidecarWriterTests : IDisposable
{
    private const int Frames = 44_100;

    private static readonly WarpMarker[] Markers = [new(0.5, 1), new(2.5, 5), new(2.53125, 5.0625)];

    private static readonly Transient[] LiveFound = [new(1_000, 1), new(20_000, 0.4f)];

    private static readonly Transient[] Detected = [new(1_100, 1)];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly WrittenWarps _written = new();

    private readonly TransientOrigins _origins = new();

    public SidecarWriterTests() => Directory.CreateDirectory(_root);

    private string Target => Path.Combine(_root, "Song (Vocal - Full).flac");

    private string Sibling => Path.Combine(_root, "Song (Instrumental - Full).flac");

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_stem_takes_its_siblings_warp_with_its_own_waveform()
    {
        Audio(Target);
        Analysis(saved: true, level: 0.25f).Write($"{Sibling}.asd");

        var outcome = await Borrower(level: 0.75f)
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Written(Sibling, null), outcome);

        var written = AnalysisFile.Read($"{Target}.asd");

        Assert.True(written.IsDefaultClipSaved);
        Assert.Equal(Markers, written.Warp.Markers, MarkerPositions.Comparer);
        Assert.Equal(0.75f, written.Audio.Overview.PeakBetween(0, Frames), 2);
        Assert.Equal(Sibling, _written.BorrowedFrom(Target));
    }

    [Fact]
    public async Task A_saved_default_clip_on_the_stem_is_never_replaced()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");
        var own = Analysis(saved: true) with
        {
            Warp = new Warp { Markers = [new(1, 2), new(3, 4)] },
        };
        own.Write($"{Target}.asd");
        var before = await File.ReadAllBytesAsync(
            $"{Target}.asd",
            TestContext.Current.CancellationToken
        );

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.AlreadyWarped>(outcome);
        Assert.Equal(
            before,
            await File.ReadAllBytesAsync($"{Target}.asd", TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task An_analysis_Live_wrote_without_a_saved_clip_is_replaced()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: false).Write($"{Target}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.Written>(outcome);
        Assert.True(AnalysisFile.Read($"{Target}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public async Task A_sibling_without_a_saved_clip_lends_nothing()
    {
        Audio(Target);
        Analysis(saved: false).Write($"{Sibling}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.NoWarpedSibling>(outcome);
        Assert.False(File.Exists($"{Target}.asd"));
    }

    [Fact]
    public async Task A_stem_of_a_different_length_is_refused()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");

        var outcome = await Borrower(frames: Frames - 645)
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.LengthsDiffer(Sibling, Frames, Frames - 645), outcome);
        Assert.False(File.Exists($"{Target}.asd"));
    }

    [Fact]
    public async Task Siblings_holding_different_warps_are_flagged_and_nothing_is_written()
    {
        var other = Path.Combine(_root, "Song (Instrumental - Clean).flac");
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");
        (
            Analysis(saved: true) with
            {
                Warp = new Warp { Markers = [new(0.6, 1), new(2.6, 5)] },
            }
        ).Write($"{other}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling, other], [], TestContext.Current.CancellationToken);

        Assert.Equal(
            [Sibling, other],
            Assert.IsType<WarpOutcome.SiblingsDisagree>(outcome).Siblings
        );
        Assert.False(File.Exists($"{Target}.asd"));
    }

    [Fact]
    public async Task Once_Live_saves_over_a_written_warp_it_is_the_users()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");
        await Borrower().BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Analysis(saved: true).Write($"{Target}.asd");
        File.SetLastWriteTimeUtc($"{Target}.asd", DateTime.UtcNow.AddMinutes(1));

        Assert.Null(_written.BorrowedFrom(Target));
    }

    [Fact]
    public async Task A_recut_vocal_takes_the_warp_of_the_vocal_before_it_not_the_instrumentals()
    {
        var earlier = Path.Combine(_root, "Song (Vocal - Lead).flac");
        WarpMarker[] shifted = [new(0.45, 1), new(2.45, 5)];
        Audio(Target);
        Audio(earlier);
        Analysis(saved: true).Write($"{Sibling}.asd");
        (Analysis(saved: true) with { Warp = new Warp { Markers = shifted } }).Write(
            $"{earlier}.asd"
        );

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [earlier], TestContext.Current.CancellationToken);

        Assert.Equal(earlier, Assert.IsType<WarpOutcome.Written>(outcome).From);
        Assert.Equal(
            shifted,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers,
            MarkerPositions.Comparer
        );
    }

    [Fact]
    public async Task Without_a_saved_cut_of_its_kind_a_stem_takes_the_instrumentals_warp()
    {
        var earlier = Path.Combine(_root, "Song (Vocal - Lead).flac");
        Audio(Target);
        Audio(earlier);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: false).Write($"{earlier}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [earlier], TestContext.Current.CancellationToken);

        Assert.Equal(Sibling, Assert.IsType<WarpOutcome.Written>(outcome).From);
        Assert.Equal(
            Markers,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers,
            MarkerPositions.Comparer
        );
    }

    [Fact]
    public async Task The_transients_Live_found_in_the_stems_own_analysis_are_kept()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: false, transients: LiveFound).Write($"{Target}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Written(Sibling, Target), outcome);
        Assert.Equal(LiveFound, AnalysisFile.Read($"{Target}.asd").Audio.Transients);
    }

    [Fact]
    public async Task A_recut_takes_the_transients_Live_found_in_the_cut_of_its_kind()
    {
        var earlier = Path.Combine(_root, "Song (Vocal - Lead).flac");
        Audio(Target);
        Audio(earlier);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: true, transients: LiveFound).Write($"{earlier}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [earlier], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Written(earlier, earlier), outcome);
        Assert.Equal(LiveFound, AnalysisFile.Read($"{Target}.asd").Audio.Transients);
    }

    [Fact]
    public async Task An_analysis_of_different_audio_lends_no_transients()
    {
        var earlier = Path.Combine(_root, "Song (Vocal - Lead).flac");
        Audio(Target);
        File.WriteAllBytes(earlier, [1, 2, 3, 4]);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: false, transients: LiveFound, frames: Frames / 2).Write($"{Target}.asd");
        Analysis(saved: false, transients: LiveFound).Write($"{earlier}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [earlier], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Written(Sibling, null), outcome);
        Assert.Equal(Detected, AnalysisFile.Read($"{Target}.asd").Audio.Transients);
    }

    [Fact]
    public async Task Transients_crateside_wrote_are_never_taken_for_Lives_even_once_the_warp_is_the_users()
    {
        var earlier = Path.Combine(_root, "Song (Vocal - Lead).flac");
        Audio(Target);
        Audio(earlier);
        Analysis(saved: true).Write($"{Sibling}.asd");
        Analysis(saved: true, transients: LiveFound).Write($"{earlier}.asd");
        _origins.RecordDetected(LiveFound, earlier, "fixed 1");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [earlier], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Written(earlier, null), outcome);
        Assert.Equal(Detected, AnalysisFile.Read($"{Target}.asd").Audio.Transients);
    }

    [Fact]
    public async Task A_stem_whose_tempo_holds_but_whose_beat_cannot_be_placed_arrives_with_Warp_off()
    {
        Audio(Target);
        // One hit a bar over a minute: enough windows to hold, too few hits to place a beat.
        var hits = Enumerable
            .Range(0, 31)
            .Select(i => new Transient((int)((0.3 + i * 2) * 44_100), 1f))
            .ToArray();
        SidecarWriter writer = new(
            new FixedDecoder(Samples(0.5f, 130 * 44_100)),
            new FixedDetector(hits),
            _written,
            _origins
        );

        var outcome = await writer.StartAsync(
            Target,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );

        Assert.Equal(new WarpOutcome.Unwarped(null, "no beat to put a marker on"), outcome);
        Assert.False(_written.IsAutoWarp(Target));
        Assert.Equal(
            Warp.Off(0).Markers,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers,
            MarkerPositions.Comparer
        );
    }

    [Fact]
    public async Task An_auto_warp_takes_the_tempo_its_transients_fit_best_around_the_reading()
    {
        Audio(Target);
        var hits = Enumerable
            .Range(0, 480)
            .Select(i => new Transient((int)(i * 30 / 120.03 * 44_100), i % 2 is 0 ? 1f : 0.5f))
            .ToArray();
        SidecarWriter writer = new(
            new FixedDecoder(Samples(0.5f, 130 * 44_100)),
            new FixedDetector(hits),
            _written,
            _origins
        );

        var outcome = await writer.StartAsync(
            Target,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );

        var started = Assert.IsType<WarpOutcome.Started>(outcome);
        Assert.Equal(120.03, started.Bpm, 3);
        Assert.Equal(120.03, AnalysisFile.Read($"{Target}.asd").Warp.TempoAt(0) ?? 0, 3);
    }

    [Fact]
    public async Task An_auto_warp_puts_its_marker_on_the_first_beat_the_loud_transients_fall_on()
    {
        Audio(Target);

        await OnTheHalfSecond()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        var written = AnalysisFile.Read($"{Target}.asd");

        Assert.Equal(0.3, written.Warp.Markers[0].Seconds, 2);
        Assert.Equal(0, written.Warp.Markers[0].Beat);
        Assert.Equal(0, written.DefaultClip?.Start ?? -1, 2);
    }

    [Fact]
    public async Task A_sure_downbeat_numbers_the_marker_within_its_bar_and_starts_the_clip_on_the_bar_line_before_the_audio()
    {
        Audio(Target);

        await OnTheHalfSecond()
            .StartAsync(Target, [], new(120, null, 1.3), ct: TestContext.Current.CancellationToken);

        var written = AnalysisFile.Read($"{Target}.asd");

        Assert.Equal(0.3, written.Warp.Markers[0].Seconds, 2);
        Assert.Equal(2, written.Warp.Markers[0].Beat);
        Assert.Equal(0, written.DefaultClip?.Start ?? -1, 2);
        Assert.Equal(-0.7, written.Warp.SecondsAt(0) ?? 0, 2);
        Assert.Equal(1.3, written.Warp.SecondsAt(4) ?? 0, 2);
    }

    [Fact]
    public async Task An_auto_warp_is_written_again_when_the_downbeat_changes_its_numbering()
    {
        Audio(Target);
        var writer = OnTheHalfSecond();
        await writer.StartAsync(
            Target,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );

        var renumbered = await writer.StartAsync(
            Target,
            [],
            new(120, null, 1.3),
            ct: TestContext.Current.CancellationToken
        );
        var again = await writer.StartAsync(
            Target,
            [],
            new(120, null, 1.3),
            ct: TestContext.Current.CancellationToken
        );

        Assert.IsType<WarpOutcome.Started>(renumbered);
        Assert.IsType<WarpOutcome.AlreadyWarped>(again);
        Assert.Equal(2, AnalysisFile.Read($"{Target}.asd").Warp.Markers[0].Beat);
        Assert.True(_written.IsAutoWarp(Target));
    }

    /// <summary>beatdetect 1.4.0 on Basement Jaxx – <i>Never Say Never</i> (<c>-pS4u1qPaiM</c>): its downbeat two beats after its first beat, at confidence 0.317.</summary>
    private static BeatReading NeverSayNever(double downbeatConfidence = 0.317) =>
        new()
        {
            Bpm = 125.99913,
            BeatOffsetMs = 232.09,
            DownbeatOffsetMs = 1184.47,
            DownbeatConfidence = downbeatConfidence,
            BeatsPerBar = 4,
            Windows =
            [
                126.0157,
                126.0074,
                126.0248,
                126.0101,
                126.0183,
                125.9959,
                126.0072,
                126.0112,
            ],
        };

    /// <summary>A transient on every beat at the reading's tempo, from its first beat.</summary>
    private SidecarWriter OnNeverSayNeversBeats(WrittenWarps written) =>
        new(
            new FixedDecoder(Samples(0.5f, 130 * 44_100)),
            new FixedDetector([
                .. Enumerable
                    .Range(0, 270)
                    .Select(i => new Transient((int)((0.23209 + i * 60 / 125.99913) * 44_100), 1f)),
            ]),
            written,
            _origins
        );

    [Fact]
    public async Task An_auto_warp_under_the_downbeat_gate_records_its_grid_and_why_its_marker_is_a_downbeat()
    {
        Audio(Target);
        var file = Path.Combine(_root, "written-warps.json");

        await OnNeverSayNeversBeats(new WrittenWarps(file))
            .StartAsync(
                Target,
                [],
                AutoWarpGrid.Of(NeverSayNever())!,
                ct: TestContext.Current.CancellationToken
            );

        var autoWarp = new WrittenWarps(file).Of(Target)?.AutoWarp;

        Assert.NotNull(autoWarp);
        Assert.Equal(126, autoWarp.Bpm, 1);
        Assert.Equal(125.99913, autoWarp.ReadBpm);
        Assert.Equal(0.232, autoWarp.MarkerSeconds, 2);
        Assert.Equal(0, autoWarp.MarkerBeat);
        Assert.Equal(0.23209, autoWarp.ReadBeatSeconds);
        Assert.Equal(AutoWarpBeat.ReadingRefinedByFold, autoWarp.BeatFrom);
        Assert.Equal(AutoWarpBar.UnsureDownbeat, autoWarp.BarFrom);
        Assert.NotNull(autoWarp.Downbeat);
        Assert.Equal(1.18447, autoWarp.Downbeat.Seconds, 5);
        Assert.Equal((0.317, 4), (autoWarp.Downbeat.Confidence, autoWarp.Downbeat.BeatsPerBar));
        Assert.Equal(2, autoWarp.ReadMarkerBeat);
        Assert.Equal(0.6, autoWarp.DownbeatSureAt);
        Assert.Equal(
            "marker on beat 1: downbeat confidence 0.32 under 0.6, so beat 1 (beatdetect said beat 3)",
            WarpWording.AutoWarpWhy(autoWarp)
        );
    }

    [Fact]
    public async Task An_auto_warp_over_the_downbeat_gate_records_that_beatdetects_downbeat_numbered_it()
    {
        Audio(Target);

        await OnNeverSayNeversBeats(_written)
            .StartAsync(
                Target,
                [],
                AutoWarpGrid.Of(NeverSayNever(downbeatConfidence: 0.71))!,
                ct: TestContext.Current.CancellationToken
            );

        var autoWarp = _written.Of(Target)?.AutoWarp;

        Assert.NotNull(autoWarp);
        Assert.Equal(2, autoWarp.MarkerBeat);
        Assert.Equal(AutoWarpBar.Downbeat, autoWarp.BarFrom);
        Assert.Equal(2, AnalysisFile.Read($"{Target}.asd").Warp.Markers[0].Beat);
        Assert.Equal(
            "marker on beat 3: beatdetect's downbeat, confidence 0.71",
            WarpWording.AutoWarpWhy(autoWarp)
        );
    }

    [Fact]
    public async Task An_auto_warp_keeps_its_reasons_when_its_clip_is_recolored()
    {
        Audio(Target);
        var writer = OnNeverSayNeversBeats(_written);
        await writer.StartAsync(
            Target,
            [],
            AutoWarpGrid.Of(NeverSayNever())!,
            ct: TestContext.Current.CancellationToken
        );

        writer.Level(Target, 0.5f);

        Assert.Equal(AutoWarpBar.UnsureDownbeat, _written.Of(Target)?.AutoWarp?.BarFrom);
    }

    private SidecarWriter OnTheHalfSecond() =>
        new(
            new FixedDecoder(Samples(0.5f, 130 * 44_100)),
            new FixedDetector([
                .. Enumerable
                    .Range(0, 240)
                    .Select(i => new Transient((int)((0.3 + i * 0.5) * 44_100), 1f)),
            ]),
            _written,
            _origins
        );

    [Fact]
    public async Task Every_stem_of_a_group_gets_the_same_marker_whatever_its_own_transients_say()
    {
        var reference = Path.Combine(_root, "Song (Instrumental - Full).flac");
        Audio(reference);
        Audio(Target);
        SidecarWriter writer = new(
            new LevelDecoder(),
            new PhaseByLevelDetector(),
            _written,
            _origins
        );

        await writer.StartAsync(
            reference,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );
        await writer.StartAsync(
            Target,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken,
            timingFrom: reference
        );

        Assert.Equal(
            AnalysisFile.Read($"{reference}.asd").Warp.Markers,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers
        );
        Assert.Equal(0.3, AnalysisFile.Read($"{Target}.asd").Warp.Markers[0].Seconds, 2);
    }

    [Fact]
    public async Task The_transients_a_auto_warp_carries_are_recorded_with_the_detector_that_found_them()
    {
        Audio(Target);

        await Borrower()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Assert.Equal(
            new TransientOrigin("Song (Vocal - Full).flac", "fixed 1", null),
            _origins.Of(AnalysisFile.Read($"{Target}.asd").Audio.Transients, Target)
        );
    }

    [Fact]
    public async Task An_auto_warp_never_lends()
    {
        Audio(Target);
        Audio(Sibling);
        await Borrower()
            .StartAsync(
                Sibling,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.NoWarpedSibling>(outcome);
    }

    [Fact]
    public async Task A_lent_warp_replaces_a_auto_warp()
    {
        Audio(Target);
        await Borrower()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );
        Analysis(saved: true).Write($"{Sibling}.asd");

        var outcome = await Borrower()
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.Written>(outcome);
        Assert.Equal(
            Markers,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers,
            MarkerPositions.Comparer
        );
        Assert.False(_written.IsAutoWarp(Target));
    }

    [Fact]
    public async Task Once_Live_saves_over_a_auto_warp_it_is_the_users_warp()
    {
        Audio(Target);
        await Borrower()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Analysis(saved: true).Write($"{Target}.asd");
        File.SetLastWriteTimeUtc($"{Target}.asd", DateTime.UtcNow.AddMinutes(1));

        Assert.False(_written.IsAutoWarp(Target));
        Assert.IsType<WarpOutcome.AlreadyWarped>(
            await Borrower()
                .StartAsync(
                    Target,
                    [],
                    new(90, null, null),
                    ct: TestContext.Current.CancellationToken
                )
        );
    }

    [Fact]
    public async Task An_auto_warp_carries_the_stems_clip_gain_from_its_first_write()
    {
        Audio(Target);

        await Leveling(lufs: -20)
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Assert.Equal(PlusSixDb, AnalysisFile.Read($"{Target}.asd").Clip.SampleVolume, 4);
    }

    [Fact]
    public async Task A_lent_warp_carries_the_borrowers_gain_not_the_lenders()
    {
        Audio(Target);
        (
            Analysis(saved: true) with
            {
                Clip = new Clip { LoopEnd = 5, SampleVolume = 0.25f },
            }
        ).Write($"{Sibling}.asd");

        await Leveling(lufs: -20)
            .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken);

        Assert.Equal(PlusSixDb, AnalysisFile.Read($"{Target}.asd").Clip.SampleVolume, 4);
    }

    [Fact]
    public async Task A_stem_with_no_auto_warp_gets_a_saved_clip_with_Warp_off_over_the_whole_file()
    {
        Audio(Target);

        var outcome = await Leveling(lufs: -20)
            .UnwarpAsync(Target, [], TestContext.Current.CancellationToken);

        Assert.Equal(new WarpOutcome.Unwarped(null), outcome);

        var written = AnalysisFile.Read($"{Target}.asd");
        Assert.True(written.IsDefaultClipSaved);
        Assert.False(written.Warp.IsWarped);
        Assert.Equal(Warp.Off(0).Markers, written.Warp.Markers, MarkerPositions.Comparer);
        Assert.Equal(
            (0.0, 1.0, 1.0, false),
            (
                written.Clip.LoopStart,
                written.Clip.LoopEnd,
                written.Clip.OutMarker,
                written.Clip.LoopOn
            )
        );
        Assert.Equal(ClipColors.For(Target), written.Clip.Color);
        Assert.Equal(PlusSixDb, written.Clip.SampleVolume, 4);
        Assert.True(_written.Of(Target) is { IsUnwarped: true, IsAutoWarp: false, From: null });
    }

    [Fact]
    public async Task A_clip_with_Warp_off_keeps_the_reason_it_was_written()
    {
        Audio(Target);

        var outcome = await Leveling(lufs: -20)
            .UnwarpAsync(
                Target,
                [],
                TestContext.Current.CancellationToken,
                because: "no tempo reading yet"
            );

        Assert.Equal(new WarpOutcome.Unwarped(null, "no tempo reading yet"), outcome);
        Assert.Equal("no tempo reading yet", _written.Of(Target)?.WarpOffBecause);
    }

    [Fact]
    public async Task A_clip_with_Warp_off_never_lends()
    {
        Audio(Target);
        Audio(Sibling);
        await Borrower().UnwarpAsync(Sibling, [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.NoWarpedSibling>(
            await Borrower()
                .BorrowAsync(Target, [Sibling], [], TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task An_auto_warp_and_a_clip_with_Warp_off_replace_each_other_as_the_tempo_allows()
    {
        Audio(Target);
        await Steady().UnwarpAsync(Target, [], TestContext.Current.CancellationToken);

        Assert.IsType<WarpOutcome.Started>(
            await Steady()
                .StartAsync(
                    Target,
                    [],
                    new(120, null, null),
                    ct: TestContext.Current.CancellationToken
                )
        );
        Assert.IsType<WarpOutcome.Unwarped>(
            await Steady().UnwarpAsync(Target, [], TestContext.Current.CancellationToken)
        );
        Assert.IsType<WarpOutcome.AlreadyWarped>(
            await Steady().UnwarpAsync(Target, [], TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task A_stem_whose_beats_one_tempo_does_not_hold_gets_Warp_off_instead_of_a_auto_warp()
    {
        Audio(Target);

        var outcome = await Steady(jumpAt: 35, jumpSeconds: 0.04)
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        var unwarped = Assert.IsType<WarpOutcome.Unwarped>(outcome);
        Assert.Matches(
            @"^(the tempo steps part-way|one tempo misses by \d+ ms)$",
            unwarped.Because
        );
        var written = AnalysisFile.Read($"{Target}.asd");
        Assert.False(written.Warp.IsWarped);
        Assert.Equal(Warp.Off(0, 120).Markers, written.Warp.Markers, MarkerPositions.Comparer);
        Assert.True(_written.Of(Target) is { IsUnwarped: true });
    }

    [Fact]
    public async Task A_clip_with_Warp_off_after_a_auto_warp_that_does_not_hold_spaces_its_pair_at_the_tempo()
    {
        Audio(Target);

        await Steady(jumpAt: 35, jumpSeconds: 0.04)
            .StartAsync(
                Target,
                [],
                new(150, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Assert.Equal(
            Warp.Off(0, 150).Markers,
            AnalysisFile.Read($"{Target}.asd").Warp.Markers,
            MarkerPositions.Comparer
        );
    }

    [Fact]
    public void Setting_the_gain_of_a_clip_with_Warp_off_that_lacks_its_pair_leaves_it_alone()
    {
        Audio(Target);
        File.WriteAllBytes($"{Target}.asd", CrashingSidecar.Bytes());

        var before = File.ReadAllBytes($"{Target}.asd");

        Assert.False(Leveling(lufs: -20).Level(Target, PlusSixDb));
        Assert.Equal(before, File.ReadAllBytes($"{Target}.asd"));
    }

    [Fact]
    public async Task An_auto_warp_written_before_the_check_is_replaced_by_Warp_off_once_its_beats_do_not_hold()
    {
        Audio(Target);
        await Steady()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        var outcome = await Steady(jumpAt: 35, jumpSeconds: 0.04)
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Assert.IsType<WarpOutcome.Unwarped>(outcome);
        Assert.False(_written.IsAutoWarp(Target));
    }

    [Fact]
    public async Task A_stem_too_quiet_on_hits_to_vouch_for_a_tempo_gets_Warp_off()
    {
        Audio(Target);

        var outcome = await Borrower()
            .StartAsync(
                Target,
                [],
                new(120, null, null),
                ct: TestContext.Current.CancellationToken
            );

        Assert.Equal(
            "too few clear transients to hold a tempo",
            Assert.IsType<WarpOutcome.Unwarped>(outcome).Because
        );
    }

    [Fact]
    public async Task A_clip_with_Warp_off_is_never_written_over_the_users_warp()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Target}.asd");

        Assert.IsType<WarpOutcome.AlreadyWarped>(
            await Borrower().UnwarpAsync(Target, [], TestContext.Current.CancellationToken)
        );
        Assert.True(AnalysisFile.Read($"{Target}.asd").Warp.IsWarped);
    }

    [Fact]
    public void A_detune_is_written_on_a_saved_default_clip_and_nothing_else_changes()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Target}.asd");

        Assert.True(Borrower().Detune(Target, -17.5));

        var written = AnalysisFile.Read($"{Target}.asd");
        Assert.Equal(-17.5f, written.Clip.PitchFine);
        Assert.Equal(1, written.Clip.LoopStart);
        Assert.Equal(Markers, written.Warp.Markers, MarkerPositions.Comparer);
    }

    [Fact]
    public void A_detune_the_user_set_is_left_alone()
    {
        Audio(Target);
        (
            Analysis(saved: true) with
            {
                Clip = new Clip { LoopEnd = 5, PitchFine = 12 },
            }
        ).Write($"{Target}.asd");

        Assert.False(Borrower().Detune(Target, -17.5));
        Assert.Equal(12f, AnalysisFile.Read($"{Target}.asd").Clip.PitchFine);
    }

    [Fact]
    public void A_detune_crateside_wrote_is_replaced_when_told_it_was_crateside_who_wrote_it()
    {
        Audio(Target);
        (
            Analysis(saved: true) with
            {
                Clip = new Clip { LoopEnd = 5, PitchFine = -17.5f },
            }
        ).Write($"{Target}.asd");

        Assert.True(Borrower().Detune(Target, 0, writtenBefore: -17.5));
        Assert.Equal(0f, AnalysisFile.Read($"{Target}.asd").Clip.PitchFine);
    }

    [Fact]
    public void A_detune_is_not_written_on_a_clip_that_was_never_saved()
    {
        Audio(Target);
        Analysis(saved: false).Write($"{Target}.asd");

        Assert.False(Borrower().Detune(Target, -17.5));
        Assert.Equal(0f, AnalysisFile.Read($"{Target}.asd").Clip.PitchFine);
    }

    [Fact]
    public void A_detune_past_fifty_cents_is_clamped()
    {
        Audio(Target);
        Analysis(saved: true).Write($"{Target}.asd");

        Assert.True(Borrower().Detune(Target, -63));
        Assert.Equal(-50f, AnalysisFile.Read($"{Target}.asd").Clip.PitchFine);
    }

    private const float PlusSixDb = 1.9952623f;

    private SidecarWriter Borrower(float level = 0.5f, int frames = Frames) =>
        new(new FixedDecoder(Samples(level, frames)), new FixedDetector(), _written, _origins);

    private SidecarWriter Steady(double jumpAt = double.PositiveInfinity, double jumpSeconds = 0) =>
        new(SteadyHits.Decoder, SteadyHits.Detector(jumpAt, jumpSeconds), _written, _origins);

    private SidecarWriter Leveling(double lufs) =>
        new(
            new FixedDecoder(Samples(0.5f, Frames)),
            new FixedDetector(),
            _written,
            _origins,
            Loudness.FakeEbur128.Gains(_ => lufs)
        );

    private static void Audio(string path) => File.WriteAllBytes(path, [1, 2, 3]);

    private static AnalysisFile Analysis(
        bool saved,
        float level = 0.5f,
        Transient[]? transients = null,
        int frames = Frames
    ) =>
        new()
        {
            Audio = AudioAnalysis.FromSamples(
                Samples(level, frames).Samples,
                2,
                transients ?? [],
                3
            ),
            Warp = new Warp { Markers = saved ? Markers : [] },
            Clip = new Clip
            {
                LoopStart = 1,
                LoopEnd = 5,
                LoopOn = false,
            },
            IsDefaultClipSaved = saved,
        };

    private static DecodedAudio Samples(float level, int frames) =>
        new([.. Enumerable.Repeat(level, frames * 2)], 2, 44_100);

    private sealed class FixedDetector(IReadOnlyList<Transient>? found = null) : ITransientDetector
    {
        public string Version => "fixed 1";

        public IReadOnlyList<Transient> Detect(DecodedAudio audio) => found ?? Detected;
    }

    /// <summary>An instrumental is loud and a vocal quiet, so a stem can be told by its level.</summary>
    private sealed class LevelDecoder : IAudioDecoder
    {
        public Task<DecodedAudio?> DecodeAsync(string path, CancellationToken ct = default) =>
            Task.FromResult<DecodedAudio?>(
                Samples(path.Contains("Instrumental") ? 0.5f : 0.25f, 130 * 44_100)
            );
    }

    /// <summary>Finds the beat at 0.3 s in the loud stem and at 0.1 s in the quiet one.</summary>
    private sealed class PhaseByLevelDetector : ITransientDetector
    {
        public string Version => "phase 1";

        public IReadOnlyList<Transient> Detect(DecodedAudio audio) =>
            [
                .. Enumerable
                    .Range(0, 240)
                    .Select(i => new Transient(
                        (int)(((audio.Samples[0] > 0.4f ? 0.3 : 0.1) + i * 0.5) * 44_100),
                        1f
                    )),
            ];
    }

    private sealed class FixedDecoder(DecodedAudio audio) : IAudioDecoder
    {
        public Task<DecodedAudio?> DecodeAsync(string path, CancellationToken ct = default) =>
            Task.FromResult<DecodedAudio?>(audio);
    }
}
