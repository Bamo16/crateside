using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Tempo;
using Crateside.Core.Warps;

namespace Crateside.Tests.Tempo;

public sealed class TempoFoldTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("crateside-fold").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(53.35, 106.70)]
    [InlineData(240, 120)]
    [InlineData(25, 100)]
    [InlineData(60, 60)]
    [InlineData(95, 95)]
    [InlineData(190, 190)]
    [InlineData(220, 220)]
    [InlineData(206.29, 206.29)]
    public void A_steady_reading_is_folded_into_the_default_range(double read, double folded) =>
        Assert.Equal(
            folded,
            new BeatReading { Bpm = read, Windows = [read, read, read] }
                .FoldedBpm!
                .Value,
            2
        );

    [Fact]
    public void A_reading_on_a_limit_stays_and_one_just_over_it_is_folded()
    {
        var range = new TempoFold(60, 220);

        Assert.Equal(1, range.Factor(60));
        Assert.Equal(1, range.Factor(220));
        Assert.Equal(2, range.Factor(59.99));
        Assert.Equal(0.5, range.Factor(220.01));
    }

    [Fact]
    public void A_lowered_ceiling_halves_what_the_default_leaves()
    {
        var reading = new BeatReading { Bpm = 206.29, Fold = new(60, 200) };

        Assert.Equal(103.145, reading.FoldedBpm!.Value, 3);
    }

    [Fact]
    public void A_drifting_reading_under_the_floor_is_not_folded()
    {
        var reading = new BeatReading { Bpm = 50, Windows = [48, 49, 50, 51, 52] };

        Assert.True(reading.Drifts);
        Assert.Equal(50, reading.FoldedBpm);

        var tempo = TrackTempo.Of(null, reading, null)!;

        Assert.Equal(50, tempo.Value);
        Assert.Null(tempo.FoldedFrom);
        Assert.Null(AutoWarpGrid.Of(reading));
    }

    [Fact]
    public void A_saved_warp_under_the_floor_is_not_folded()
    {
        var warp = new WarpTempo(53, TempoShape.Steady, 53, 53, []);
        var tempo = TrackTempo.Of(warp, new BeatReading { Bpm = 53.35 }, null)!;

        Assert.Equal(53, tempo.Value);
        Assert.Equal(TempoSource.Warp, tempo.Source);
        Assert.Equal(53, TrackTempo.Typed(53).Value);
    }

    [Theory]
    [InlineData(60, 220, null)]
    [InlineData(20, 999, null)]
    [InlineData(19, 220, "The floor must be from 20 to 999.")]
    [InlineData(1000, 999, "The floor must be from 20 to 999.")]
    [InlineData(60, 1000, "The ceiling must be from 20 to 999.")]
    [InlineData(
        60,
        119,
        "The ceiling must be at least twice the floor (120 or more), so every tempo has an octave inside the range."
    )]
    [InlineData(60, 120, null)]
    public void A_range_is_kept_only_when_it_has_an_octave_for_every_tempo(
        int floor,
        int ceiling,
        string? refusal
    ) => Assert.Equal(refusal, TempoFold.Refusal(floor, ceiling));

    [Fact]
    public void The_headline_shows_the_folded_figure_and_its_note_carries_the_raw_one()
    {
        var tempo = TrackTempo.Of(null, new BeatReading { Bpm = 53.35 }, null)!;
        var formatted = TempoFormat.Format(tempo);

        Assert.Equal(106.70, tempo.Value, 2);
        Assert.Equal(53.35, tempo.FoldedFrom);
        Assert.Contains("crateside's reading · doubled from 53.35", formatted.Note);
    }

    [Fact]
    public void A_halved_headline_says_so()
    {
        var tempo = TrackTempo.Of(
            null,
            new BeatReading { Bpm = 206.29, Fold = new(60, 200) },
            null
        )!;

        Assert.Contains("crateside's reading · halved from 206.29", TempoFormat.Format(tempo).Note);
    }

    [Fact]
    public void A_reading_inside_the_range_has_the_plain_note()
    {
        var tempo = TrackTempo.Of(null, new BeatReading { Bpm = 95 }, null)!;

        Assert.DoesNotContain("doubled", TempoFormat.Format(tempo).Note);
        Assert.Null(tempo.FoldedFrom);
    }

    [Fact]
    public void The_readings_own_line_beside_a_warp_stays_raw()
    {
        var warp = new WarpTempo(106.7, TempoShape.Steady, 106.7, 106.7, []);
        var headline = TrackTempo.Of(warp, new BeatReading { Bpm = 53.35 }, null)!;

        var line = Assert.Single(
            TempoFormat.Others(headline),
            other => other.Label == "crateside's reading"
        );

        Assert.Equal("~53", line.Figure?.Text);
        Assert.Equal("half of it", line.Comment);
    }

    [Fact]
    public async Task The_reading_given_out_by_the_reader_carries_the_range_in_force()
    {
        var floor = 60;
        var reader = new BeatReader(new Reads(), fold: () => new TempoFold(floor, 220));
        var audio = Path.Combine(_folder, "a.wav");
        File.WriteAllBytes(audio, [1]);
        await reader.MeasureAsync(audio, TestContext.Current.CancellationToken);

        Assert.Equal(53.35 * 2, reader.Read(audio)!.FoldedBpm!.Value, 2);

        floor = 20;

        Assert.Equal(53.35, reader.Read(audio)!.FoldedBpm!.Value, 2);
        Assert.Equal(53.35, reader.Read(audio)!.Bpm);
    }

    [Fact]
    public void The_grid_of_a_folded_reading_is_written_at_the_folded_tempo_and_refined_as_read()
    {
        var grid = AutoWarpGrid.Of(new BeatReading { Bpm = 53.35, BeatOffsetMs = 400 })!;

        Assert.Equal(106.70, grid.Bpm, 2);
        Assert.Equal(53.35, grid.ReadBpm, 2);
        Assert.Equal(2, grid.Factor);
        Assert.Equal(0.4, grid.BeatSeconds);
    }

    [Fact]
    public void A_halved_grid_carries_a_sure_downbeat_for_the_marker_to_keep()
    {
        var grid = AutoWarpGrid.Of(Reading(beat: 250, downbeat: 500, confidence: 0.7))!;

        Assert.Equal(120, grid.Bpm, 3);
        Assert.Equal(240, grid.ReadBpm, 3);
        Assert.Equal(0.5, grid.Factor);
        Assert.Equal(0.25, grid.BeatSeconds!.Value, 6);
        Assert.Equal(0.5, grid.DownbeatSeconds!.Value, 6);
    }

    [Fact]
    public void A_halved_grid_without_a_sure_downbeat_has_none_to_keep()
    {
        var grid = AutoWarpGrid.Of(Reading(beat: 250, downbeat: 500, confidence: 0.34))!;

        Assert.Null(grid.DownbeatSeconds);
    }

    [Fact]
    public void A_doubled_grid_keeps_the_readings_beat()
    {
        var grid = AutoWarpGrid.Of(
            new BeatReading
            {
                Bpm = 50,
                BeatOffsetMs = 300,
                DownbeatOffsetMs = 1500,
                DownbeatConfidence = 0.9,
                BeatsPerBar = 4,
            }
        )!;

        Assert.Equal(100, grid.Bpm, 3);
        Assert.Equal(0.3, grid.BeatSeconds!.Value, 6);
        Assert.Equal(1.5, grid.DownbeatSeconds!.Value, 6);
    }

    [Fact]
    public void The_reasons_lead_with_the_fold_naming_the_limit_in_force()
    {
        var doubled = AutoWarpGrid.Of(
            new BeatReading
            {
                Bpm = 53.35,
                BeatOffsetMs = 400,
                DownbeatOffsetMs = 800,
                DownbeatConfidence = 0.72,
                BeatsPerBar = 4,
            }
        )!;
        var halved = AutoWarpGrid.Of(
            new BeatReading
            {
                Bpm = 206.29,
                BeatOffsetMs = 400,
                DownbeatOffsetMs = 800,
                DownbeatConfidence = 0.34,
                BeatsPerBar = 4,
                Fold = new(60, 200),
            }
        )!;

        Assert.Equal(
            "read 53.35, doubled to 106.70 (below the 60 BPM floor); marker on beat 1: beatdetect's downbeat, confidence 0.72",
            WarpWording.AutoWarpWhy(
                WrittenAutoWarp.Of(doubled, 106.70, new WarpMarker(0.4, 0)) with
                {
                    BarFrom = AutoWarpBar.Downbeat,
                }
            )
        );
        Assert.Equal(
            "read 206.29, halved to 103.15 (above the 200 BPM ceiling); marker on beat 1: downbeat confidence 0.34 under 0.6, so beat 1, which may be the off-beat",
            WarpWording.AutoWarpWhy(WrittenAutoWarp.Of(halved, 103.15, new WarpMarker(0.4, 0)))
        );
    }

    [Fact]
    public void The_range_is_kept_in_the_warp_settings_and_a_bad_pair_reads_as_nothing_chosen()
    {
        var path = Path.Combine(_folder, "warp-settings.json");
        var store = new WarpSettingsStore(path);

        Assert.Null(store.ReadTempoRange());

        store.RememberTempoRange(50, 150);

        Assert.Equal((50, 150), store.ReadTempoRange());

        store.RememberTempoRange(50, 90);

        Assert.Null(store.ReadTempoRange());
    }

    private sealed class Reads : IProcessRunner
    {
        public Task<ProcessOutcome> RunAsync(
            ProcessRequest request,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = 0,
                    StandardOutput =
                        "lavfi.beatdetect.bpm=53.35\nlavfi.beatdetect.confidence=0.9\n",
                    StandardError = string.Empty,
                }
            );
    }

    private static BeatReading Reading(double beat, double downbeat, double confidence) =>
        new()
        {
            Bpm = 240,
            BeatOffsetMs = beat,
            DownbeatOffsetMs = downbeat,
            DownbeatConfidence = confidence,
            BeatsPerBar = 4,
        };
}
