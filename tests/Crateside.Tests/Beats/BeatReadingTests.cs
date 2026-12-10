using System.Globalization;
using AbleKit.Tags;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Library;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Tempo;
using Crateside.Core.Warps;
using Crateside.Tests.Ableton;

namespace Crateside.Tests.Beats;

public sealed class BeatReadingTests
{
    private static readonly string Corpus = Environment.SpecialFolder.UserProfile.GetFolderPath(
        "Music",
        "Stems",
        "BPM Corpus"
    );

    [Fact]
    public void Windows_that_agree_to_a_few_hundredths_do_not_drift() =>
        Assert.False(
            new BeatReading { Windows = [174.07, 174.02, 173.99, 173.97, 173.99, 173.99] }.Drifts
        );

    [Fact]
    public void A_window_read_at_double_tempo_is_left_out_rather_than_folded_in()
    {
        double[] steady = [97.16, 97.2, 97.18, 97.21, 97.17];

        Assert.Equal(BeatReading.Spread(steady), BeatReading.Spread([.. steady, 194.9]));
    }

    [Fact]
    public void Under_three_windows_in_one_octave_says_nothing() =>
        Assert.Null(BeatReading.Spread([120, 121, 60.2]));

    [Fact]
    public void The_spread_matches_the_corpus_script_on_every_track_it_scored()
    {
        var scored = Path.Combine(Corpus, "2026-09-28 steadiness", "windows-octave.tsv");
        Assert.SkipUnless(File.Exists(scored), $"{scored} not present on this machine.");

        var lines = File.ReadAllLines(scored);
        var header = lines[0].Split('\t');
        int Column(string name) => Array.IndexOf(header, name);

        var compared = 0;

        foreach (var fields in lines.Skip(1).Select(line => line.Split('\t')))
        {
            double[] windows =
            [
                .. fields[Column("readings")]
                    .Split(' ')
                    .Select(bpm => double.Parse(bpm, CultureInfo.InvariantCulture)),
            ];
            var expected = fields[Column("iqr2")] is { Length: > 0 } iqr
                ? double.Parse(iqr, CultureInfo.InvariantCulture)
                : (double?)null;

            var spread = BeatReading.Spread(windows);

            Assert.Equal(expected is null, spread is null);
            if (expected is { } value)
                Assert.Equal(value, spread!.Value, 0.0006);

            compared++;
        }

        Assert.True(compared > 400, $"only {compared} tracks compared");
    }

    [Fact]
    public void The_last_value_of_each_figure_is_the_reading()
    {
        var detected = BeatReader.Parse(
            """
            frame:1    pts:4096    pts_time:0.0928
            lavfi.beatdetect.bpm=0.00
            lavfi.beatdetect.confidence=0.000
            frame:2    pts:8192    pts_time:0.1857
            lavfi.beatdetect.bpm=173.99
            lavfi.beatdetect.confidence=0.144
            lavfi.beatdetect.beat_interval_ms=344.86
            lavfi.beatdetect.beat_offset_ms=31.6
            """
        );

        Assert.Equal(173.99, detected.Bpm);
        Assert.Equal(0.144, detected.Confidence);
        Assert.Equal(344.86, detected.BeatIntervalMs);
        Assert.Null(detected.TempoSpread);
    }

    [Fact]
    public void The_final_frame_of_a_1_1_build_carries_its_spread_at_full_precision()
    {
        var detected = BeatReader.Parse(
            """
            frame:2569 pts:10522624 pts_time:238.608254
            lavfi.beatdetect.bpm=183.24584
            lavfi.beatdetect.confidence=0.126
            lavfi.beatdetect.beat_interval_ms=327.4290
            lavfi.beatdetect.beat_offset_ms=26.06
            lavfi.beatdetect.tempo_spread=2.234
            lavfi.beatdetect.candidate0=184.224:0.148:234.6
            lavfi.beatdetect.final=1
            lavfi.beatdetect.version=1.1.0
            """
        );

        Assert.Equal(183.24584, detected.Bpm);
        Assert.Equal(0.126, detected.Confidence);
        Assert.Equal(327.4290, detected.BeatIntervalMs);
        Assert.Equal(2.234, detected.TempoSpread);
    }

    [Fact]
    public void A_1_3_build_final_frame_gives_the_grid_downbeat_candidates_and_segments()
    {
        var detected = BeatReader.Parse(
            """
            frame:3070 pts:12574720 pts_time:285.141043
            lavfi.beatdetect.bpm=180.35088
            lavfi.beatdetect.tempo_segment2=0:1:99
            frame:3071 pts:12578816 pts_time:285.233923
            lavfi.beatdetect.bpm=134.99356
            lavfi.beatdetect.confidence=0.195
            lavfi.beatdetect.beat_interval_ms=444.4656
            lavfi.beatdetect.beat_offset_ms=60.75
            lavfi.beatdetect.tempo_spread=0.139
            lavfi.beatdetect.candidate0=67.436:0.136:306.5
            lavfi.beatdetect.candidate1=135.087:0.163:221.0
            lavfi.beatdetect.tempo_segment0=0:262777:135.00671
            lavfi.beatdetect.tempo_segment1=262777:285222:135.66048
            lavfi.beatdetect.tempo_wander=0.571
            lavfi.beatdetect.downbeat_offset_ms=1394.15
            lavfi.beatdetect.beats_per_bar=4
            lavfi.beatdetect.downbeat_confidence=0.029
            lavfi.beatdetect.final=1
            """
        );

        Assert.Equal(60.75, detected.BeatOffsetMs);
        Assert.Equal(1394.15, detected.DownbeatOffsetMs);
        Assert.Equal(0.029, detected.DownbeatConfidence);
        Assert.Equal(4, detected.BeatsPerBar);
        Assert.Equal(0.571, detected.TempoWander);
        Assert.Equal(
            [new BeatCandidate(67.436, 0.136, 306.5), new BeatCandidate(135.087, 0.163, 221.0)],
            detected.Candidates
        );
        Assert.Equal(
            [new TempoSegment(0, 262777, 135.00671), new TempoSegment(262777, 285222, 135.66048)],
            detected.Segments
        );
    }

    [Fact]
    public void The_final_frame_printed_by_the_1_5_0_release_is_read_and_its_new_keys_are_tolerated()
    {
        var detected = BeatReader.Parse(
            File.ReadAllText(
                Path.Combine(
                    AppContext.BaseDirectory,
                    "Fixtures",
                    "beatdetect-1.5.0-final-frame.txt"
                )
            )
        );

        Assert.Equal(119.99467, detected.Bpm);
        Assert.Equal(0.689, detected.Confidence);
        Assert.Equal(500.0222, detected.BeatIntervalMs);
        Assert.Equal(489.05, detected.BeatOffsetMs);
        Assert.Equal(1989.11, detected.DownbeatOffsetMs);
        Assert.Equal(0.990, detected.DownbeatConfidence);
        Assert.Equal(4, detected.BeatsPerBar);
        Assert.Equal(0.004, detected.TempoWander);
        Assert.Null(detected.TempoSpread);
        Assert.Equal(new BeatCandidate(119.943, 0.789, 479.8), detected.Candidates[1]);
        Assert.Equal(5, detected.Candidates.Count);
        Assert.Equal([new TempoSegment(0, 39975, 119.99467)], detected.Segments);
    }

    [Fact]
    public void The_final_frame_printed_by_the_1_6_0_release_is_read_and_its_new_keys_are_tolerated()
    {
        var detected = BeatReader.Parse(
            File.ReadAllText(
                Path.Combine(
                    AppContext.BaseDirectory,
                    "Fixtures",
                    "beatdetect-1.6.0-final-frame.txt"
                )
            )
        );

        Assert.Equal(119.99506, detected.Bpm);
        Assert.Equal(0.697, detected.Confidence);
        Assert.Equal(500.0206, detected.BeatIntervalMs);
        Assert.Equal(489.40, detected.BeatOffsetMs);
        Assert.Equal(489.40, detected.DownbeatOffsetMs);
        Assert.Equal(0.381, detected.DownbeatConfidence);
        Assert.Equal(4, detected.BeatsPerBar);
        Assert.Equal(0.004, detected.TempoWander);
        Assert.Equal(new BeatCandidate(119.948, 0.842, 472.4), detected.Candidates[1]);
        Assert.Equal(5, detected.Candidates.Count);
        Assert.Equal([new TempoSegment(0, 39975, 119.99506)], detected.Segments);
    }

    [Fact]
    public void The_final_frame_printed_by_the_1_7_0_release_is_read()
    {
        var detected = BeatReader.Parse(
            File.ReadAllText(
                Path.Combine(
                    AppContext.BaseDirectory,
                    "Fixtures",
                    "beatdetect-1.7.0-final-frame.txt"
                )
            )
        );

        Assert.Equal(119.99503, detected.Bpm);
        Assert.Equal(0.709, detected.Confidence);
        Assert.Equal(500.0207, detected.BeatIntervalMs);
        Assert.Equal(477.02, detected.BeatOffsetMs);
        Assert.Equal(477.02, detected.DownbeatOffsetMs);
        Assert.Equal(0.381, detected.DownbeatConfidence);
        Assert.Equal(4, detected.BeatsPerBar);
        Assert.Equal(0.005, detected.TempoWander);
        Assert.Equal(new BeatCandidate(119.947, 0.938, 465.3), detected.Candidates[1]);
        Assert.Equal(5, detected.Candidates.Count);
        Assert.Equal([new TempoSegment(0, 39975, 119.99503)], detected.Segments);
    }

    [Fact]
    public void No_tempo_reported_reads_as_none() =>
        Assert.Null(BeatReader.Parse("lavfi.beatdetect.bpm=0.00").Bpm);

    [Theory]
    [InlineData(191.7, new[] { 0, 30, 60, 90, 120, 150 })]
    [InlineData(60, new[] { 0, 30 })]
    [InlineData(12, new[] { 0 })]
    public void Only_full_windows_are_read(double seconds, int[] starts) =>
        Assert.Equal(starts, BeatReader.WindowStarts(seconds));

    [Theory]
    [InlineData("Darude - Sandstorm (Radio Edit).flac", "Instrumental", true)]
    [InlineData("Adele - Hello (Instrumental - Full).flac", "Instrumental", true)]
    [InlineData("Adele - Hello (Instrumental - Full).flac", "Vocal", false)]
    [InlineData("Adele - Hello (Instrumental - Full).flac", null, true)]
    [InlineData("Adele - Hello (Drums).flac", null, false)]
    public void Ableton_s_type_decides_and_the_name_only_when_there_is_no_type(
        string file,
        string? type,
        bool instrumental
    ) =>
        Assert.Equal(
            instrumental,
            BeatReader.IsInstrumental(
                file,
                type is null ? null : TestTags.Of(file, [$"Type|{type}"])
            )
        );

    [Fact]
    public void A_kept_source_used_as_the_instrumental_is_read_too()
    {
        const string Name = "Darude - Sandstorm (Radio Edit).flac";
        var library = RealPaths.Library();
        Assert.SkipUnless(
            Directory.EnumerateFiles(library, Name, SearchOption.AllDirectories).Any(),
            $"{Name} is not in the library on this machine."
        );

        Assert.Contains(
            BeatReader.Instrumentals(RealPaths.Create(), new FolderInfoReader()),
            file => Path.GetFileName(file) == Name
        );
    }

    [Fact]
    public void The_drift_flag_is_counted_against_each_warp_shape()
    {
        LibrarySong[] songs =
        [
            Song(TempoShape.Steady, [128, 128.01, 128, 128.01]),
            Song(TempoShape.Drifting, [96, 97, 98, 99]),
            Song(TempoShape.Drifting, [96, 96, 96, 96]),
            Song(TempoShape.Drifting, [96]),
        ];

        Assert.Equal(
            [
                new DriftCount(TempoShape.Steady, 0, 1),
                new DriftCount(TempoShape.MostlySteady, 0, 0),
                new DriftCount(TempoShape.Drifting, 1, 2),
            ],
            DriftCount.From(songs)
        );
    }

    [Fact]
    public async Task A_real_instrumental_reads_at_its_warped_tempo_and_is_kept_until_it_changes()
    {
        var audio = Path.Combine(RealPaths.Library(), "1991 - If Only (Instrumental - Full).flac");
        Assert.SkipUnless(File.Exists(audio), $"{audio} not present on this machine.");

        var reader = new BeatReader(new ProcessRunner());
        Assert.NotNull(await reader.RefreshBuildAsync(TestContext.Current.CancellationToken));

        var reading = await reader.MeasureAsync(audio, TestContext.Current.CancellationToken);

        Assert.Equal(174, reading.Bpm!.Value, 0.5);
        Assert.Equal(6, reading.Windows.Count);
        Assert.False(reading.Drifts);
        Assert.Same(reading, reader.Read(audio));
    }

    /// <summary>Seven Lions, OAKS - Summer (tqeWraoXsd0): read 173.33 whole, 87 / 130 x3 / 87 / 130 by window, a hand warp at 130.</summary>
    private static BeatReading Summer() =>
        new()
        {
            Bpm = 173.33459,
            Confidence = 0.116,
            BeatOffsetMs = 5.34,
            DownbeatOffsetMs = 351.49,
            DownbeatConfidence = 0.246,
            BeatsPerBar = 4,
            Windows = [86.557, 129.9805, 129.9843, 129.9933, 86.7075, 129.9853],
        };

    [Fact]
    public void A_whole_read_at_four_thirds_of_what_most_windows_agree_on_settles_on_the_windows()
    {
        var reading = Summer();

        Assert.False(reading.Drifts);
        Assert.Equal(129.9848, reading.SettledBpm!.Value, 3);
        Assert.Equal(129.9848, TrackTempo.AutoWarpBpm(reading)!.Value, 3);
        Assert.Equal(129.9848, reading.FoldedBpm!.Value, 3);

        var grid = AutoWarpGrid.Of(reading)!;

        Assert.Equal(129.9848, grid.ReadBpm, 3);
        Assert.Null(grid.BeatSeconds);
        Assert.Null(grid.DownbeatSeconds);
    }

    [Theory]
    [InlineData(173.33, 130)]
    [InlineData(86.67, 130)]
    [InlineData(195, 130)]
    [InlineData(97.5, 130)]
    [InlineData(346.67, 130)]
    public void A_metrical_ratio_in_any_octave_is_recognised(double whole, double windows) =>
        Assert.True(BeatReading.IsMetricalRatio(whole / windows));

    [Theory]
    [InlineData(130, 130)]
    [InlineData(260, 130)]
    [InlineData(65, 130)]
    [InlineData(150, 130)]
    [InlineData(160, 130)]
    public void A_same_tempo_in_any_octave_or_an_unrelated_one_is_not(
        double whole,
        double windows
    ) => Assert.False(BeatReading.IsMetricalRatio(whole / windows));

    [Fact]
    public void A_real_tempo_step_between_two_halves_keeps_the_whole_read()
    {
        var reading = new BeatReading
        {
            Bpm = 160,
            Windows = [120, 120, 120, 160, 160, 160],
        };

        Assert.Equal(160, reading.SettledBpm);
    }

    [Fact]
    public void A_whole_read_the_windows_do_not_outvote_is_kept()
    {
        var reading = new BeatReading
        {
            Bpm = 173.33,
            Windows = [130, 130, 130, 87, 87, 87, 87],
        };

        Assert.Equal(173.33, reading.SettledBpm);
    }

    [Fact]
    public void A_reading_in_its_own_level_keeps_its_beat_and_downbeat()
    {
        var grid = AutoWarpGrid.Of(
            new BeatReading
            {
                Bpm = 130,
                BeatOffsetMs = 12,
                DownbeatOffsetMs = 12,
                DownbeatConfidence = 0.9,
                BeatsPerBar = 4,
                Windows = [130, 130, 130, 130],
            }
        )!;

        Assert.Equal(0.012, grid.BeatSeconds!.Value, 6);
        Assert.Equal(0.012, grid.DownbeatSeconds!.Value, 6);
    }

    private static LibrarySong Song(TempoShape shape, double[] windows) =>
        new()
        {
            Song = Guid.NewGuid().ToString("n"),
            Name = "song",
            Tempo = new WarpTempo(windows[0], shape, windows.Min(), windows.Max(), []),
            Beats = new BeatReading { Windows = windows },
        };
}
