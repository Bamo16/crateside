using AbleKit.Analysis;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Warps;

namespace Crateside.Tests.SourceOffsets;

/// <summary>ADR 0126: what a swap to another version of the mix carries, by the run each point sits in.</summary>
public sealed class SwapCarryTests
{
    private const int Rate = 16_000;
    private const double SourceSeconds = 40;

    private static readonly float[] Mix = Noise(40, seed: 1);

    [Fact]
    public void A_hand_warp_carries_marker_by_marker_over_a_mix_with_two_milliseconds_put_in()
    {
        var gap = Rate / 500;
        var source = (float[])[.. Mix[..(22 * Rate)], .. new float[gap], .. Mix[(22 * Rate)..]];
        var reading = OffsetMeasurer.Measure(
            Mix,
            source,
            Rate,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(OffsetVerdict.Aligned, reading.Verdict);
        Assert.Equal(2, reading.Runs.Count);

        var plan = SwapCarry.Plan(
            reading,
            HandWarped(clipStartBeat: 64, (8, 16), (14, 28), (32, 64), (38, 76)),
            savedOver: null,
            sourceSeconds: 40.002
        );

        Assert.Equal(CarryKind.HandWarp, plan.Kind);
        Assert.Empty(plan.NotCarried);

        // Before the insertion each marker sits where it was; after it, 2 ms later.
        Assert.Equal([8, 14, 32.002, 38.002], plan.Markers.Select(marker => marker.Seconds));
        Assert.Equal([16, 28, 64, 76], plan.Markers.Select(marker => marker.Beat));
        Assert.Equal(32.002, plan.ClipStartSeconds);
    }

    [Fact]
    public void A_marker_in_a_stretch_no_run_covers_stops_the_carry_and_is_named()
    {
        var reading = Aligned(runs: [new(0, 20, 0), new(30, 40, -32)]);

        var plan = SwapCarry.Plan(
            reading,
            HandWarped(clipStartBeat: 8, (5, 10), (25, 50), (35, 70)),
            savedOver: null,
            sourceSeconds: 40
        );

        Assert.Equal(CarryKind.Nothing, plan.Kind);
        Assert.Contains("marker 2", plan.WhyNot);
        Assert.Contains("20-30 s", plan.WhyNot);
        Assert.Empty(plan.Markers);
    }

    [Fact]
    public void An_auto_warp_with_a_clip_start_carries_only_the_clip_start()
    {
        var auto = new WrittenAutoWarp(
            120,
            120,
            0.5,
            0,
            null,
            null,
            default,
            AutoWarpGrid.DownbeatSureAt
        );
        var saved = Saved(
            clipStartBeat: 40,
            new WarpMarker(0.5, 0),
            new WarpMarker(0.5 + (60.0 / 120 / 32), 1.0 / 32)
        );
        var reading = Aligned(runs: [new(0, 40, -176)]);

        var plan = SwapCarry.Plan(reading, saved, auto, sourceSeconds: 40);

        Assert.Equal(CarryKind.ClipStartOnly, plan.Kind);
        Assert.Empty(plan.Markers);
        Assert.Equal(20.5 + (176.0 / 44_100), plan.ClipStartSeconds!.Value, precision: 9);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    public void A_halved_or_doubled_auto_warp_carries_whole_even_when_the_file_is_not_on_one_offset(
        double factor
    )
    {
        var auto = new WrittenAutoWarp(
            120,
            120,
            0.5,
            0,
            null,
            null,
            default,
            AutoWarpGrid.DownbeatSureAt
        );
        var saved = Saved(
            clipStartBeat: 8,
            new WarpMarker(0.5, 0),
            new WarpMarker(0.5 + (60.0 / 120 / 32), factor / 32)
        );
        var reading = Aligned(runs: [new(0, 40, 0)]) with { Verdict = OffsetVerdict.Edit };

        var plan = SwapCarry.Plan(reading, saved, auto, sourceSeconds: 40);

        Assert.Equal(CarryKind.HandWarp, plan.Kind);
        Assert.Equal(2, plan.Markers.Count);
        Assert.Equal(factor / 32, plan.Markers[1].Beat, precision: 9);
        Assert.NotNull(plan.ClipStartSeconds);
    }

    [Fact]
    public void An_edit_carried_at_its_main_offset_moves_each_point_by_that_offset()
    {
        var edit = Aligned(runs: [new(0, 30, 12_128), new(30, 40, 0)]) with
        {
            Verdict = OffsetVerdict.Edit,
        };
        var atMain = edit with
        {
            Verdict = OffsetVerdict.Aligned,
            Offset = 12_128,
            Runs = [new(0, 40, 12_128)],
        };
        var saved = HandWarped(clipStartBeat: 16, (8, 16), (14, 28), (32, 64));

        Assert.Equal(CarryKind.Nothing, SwapCarry.Plan(edit, saved, null, 40).Kind);

        var plan = SwapCarry.Plan(atMain, saved, null, 40);

        Assert.Equal(CarryKind.HandWarp, plan.Kind);
        Assert.Equal(8 - (12_128 / 44_100.0), plan.Markers[0].Seconds, precision: 9);
    }

    [Fact]
    public void The_line_up_button_says_the_main_offset_in_seconds()
    {
        var offer = new SwapOffer(
            "a",
            "b",
            "u",
            "f",
            "m",
            Aligned(runs: []),
            null,
            WavePeaks.OfDecoded(new DecodedAudio([0.5f, 0.5f], 1, 44_100), 10),
            DateTimeOffset.UtcNow
        )
        {
            MainOffset = 12_128,
        };

        Assert.Equal("Line up at +0.275 s and carry", SwapWording.LineUp(offer));
        Assert.Equal("3 of 12 windows done.", SwapWording.Progress((3, 12)));
        Assert.Null(SwapWording.Progress(null));
    }

    [Fact]
    public void A_marker_moved_by_five_milliseconds_is_a_hand_warp_not_the_auto_warp()
    {
        var auto = new WrittenAutoWarp(
            120,
            120,
            0.5,
            0,
            null,
            null,
            default,
            AutoWarpGrid.DownbeatSureAt
        );
        var saved = Saved(
            clipStartBeat: 40,
            new WarpMarker(0.505, 0),
            new WarpMarker(0.505 + (60.0 / 120 / 32), 1.0 / 32)
        );

        var plan = SwapCarry.Plan(Aligned(runs: [new(0, 40, 0)]), saved, auto, 40);

        Assert.Equal(CarryKind.HandWarp, plan.Kind);
    }

    [Fact]
    public void A_hand_warp_waits_on_one_offset_but_the_clip_start_still_moves_by_its_run()
    {
        var reading = Aligned(runs: [new(0, 40, 0)]) with { Verdict = OffsetVerdict.Edit };

        var plan = SwapCarry.Plan(
            reading,
            HandWarped(clipStartBeat: 40, (5, 10), (10, 20)),
            savedOver: null,
            sourceSeconds: 40
        );

        Assert.Equal(CarryKind.Nothing, plan.Kind);
        Assert.Equal(20, plan.ClipStartSeconds);
        Assert.Contains("one offset", plan.WhyNot);
    }

    [Fact]
    public void A_clip_start_in_no_run_is_listed_as_not_carried()
    {
        var reading = Aligned(runs: [new(0, 20, 0)]);

        var plan = SwapCarry.Plan(
            reading,
            HandWarped(clipStartBeat: 60, (5, 10), (10, 20)),
            savedOver: null,
            sourceSeconds: 40
        );

        Assert.Null(plan.ClipStartSeconds);
        Assert.Single(plan.NotCarried, one => one.What == "the clip start");
    }

    [Theory]
    [InlineData(10.01, 20.0)]
    [InlineData(10.2, null)]
    [InlineData(9.95, 20.0)]
    public void A_carried_clip_start_takes_the_bar_line_within_a_quarter_beat_or_none(
        double seconds,
        double? bar
    )
    {
        var warp = new Warp { Markers = [new(0, 0), new(60, 120)], TimeSignature = new(4, 4) };

        Assert.Equal(bar, SwapCarry.SnapToBar(warp, seconds));
    }

    private static OffsetReading Aligned(IReadOnlyList<OffsetRun> runs) =>
        new()
        {
            Verdict = OffsetVerdict.Aligned,
            SampleRate = 44_100,
            WindowSeconds = 5,
            Offset = 0,
            Runs = runs,
        };

    /// <summary>A saved sidecar at 120 BPM whose clip starts at the given beat.</summary>
    private static AnalysisFile Saved(double clipStartBeat, params WarpMarker[] markers) =>
        new()
        {
            Audio = AudioAnalysis.FromSamples([.. Enumerable.Repeat(0.5f, 44_100)], 1, [], 3),
            Warp = new Warp { Markers = markers, TimeSignature = new(4, 4) },
            Clip = new Clip
            {
                LoopStart = clipStartBeat,
                LoopEnd = clipStartBeat + 8,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        };

    private static AnalysisFile HandWarped(
        double clipStartBeat,
        params (double Seconds, double Beat)[] markers
    ) =>
        Saved(
            clipStartBeat,
            [.. markers.Select(marker => new WarpMarker(marker.Seconds, marker.Beat))]
        );

    /// <summary>Noise whose loudness swells and fades, so every window has its own character.</summary>
    private static float[] Noise(int seconds, int seed)
    {
        var random = new Random(seed);
        var samples = new float[seconds * Rate];

        for (var i = 0; i < samples.Length; i++)
            samples[i] =
                (float)(random.NextDouble() - 0.5)
                * (0.4f + (0.6f * (float)Math.Abs(Math.Sin(i / (Rate * 1.7)))));

        return samples;
    }
}
