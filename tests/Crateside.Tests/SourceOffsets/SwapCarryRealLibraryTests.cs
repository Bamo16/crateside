using AbleKit.Analysis;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Warps;

namespace Crateside.Tests.SourceOffsets;

/// <summary>ADR 0126's made pair: the SUPADOPA mix with 2 ms put in the middle, read-only on the real file.</summary>
public sealed class SwapCarryRealLibraryTests
{
    private const string Mix = @"P:\RYAN\Ableton\Mashup Samples\Ayatsuno Yuni - SUPADOPA.flac";
    private const double InsertedAt = 102.5;

    [Fact]
    public async Task A_hand_warp_over_the_mix_with_two_milliseconds_put_in_carries_marker_by_marker()
    {
        var (reading, rate, seconds) = await MeasuredAsync();

        Assert.Equal(OffsetVerdict.Aligned, reading.Verdict);
        Assert.InRange(reading.Offset!.Value, -(rate / 500), 0);

        var gap = rate / 500;
        var run1 = reading.Runs.First(run => run.Offset == 0);
        var run2 = reading.Runs.First(run => run.Offset == -gap);

        // One marker well inside each run, the second after the insertion.
        var before = run1.From + 10;
        var after = run2.To - 10;
        var plan = SwapCarry.Plan(
            reading,
            HandWarped(
                clipStartBeat: after * 2,
                (before, before * 2),
                (before + 7.3, (before + 7.3) * 2),
                (after, after * 2)
            ),
            savedOver: null,
            sourceSeconds: seconds
        );

        Assert.Equal(CarryKind.HandWarp, plan.Kind);
        Assert.Equal(before, plan.Markers[0].Seconds, precision: 9);
        Assert.Equal(before + 7.3, plan.Markers[1].Seconds, precision: 9);
        Assert.Equal(after + ((double)gap / rate), plan.Markers[2].Seconds, precision: 9);
        Assert.Equal(after + ((double)gap / rate), plan.ClipStartSeconds!.Value, precision: 9);
    }

    [Fact]
    public async Task A_marker_in_the_stretch_between_the_two_runs_stops_the_carry_and_is_named()
    {
        var (reading, rate, seconds) = await MeasuredAsync(replaced: 15);
        var gap = rate / 500;

        Assert.Equal(OffsetVerdict.Aligned, reading.Verdict);

        var run1 = reading.Runs.First(run => run.Offset == 0);
        var run2 = reading.Runs.First(run => run.Offset == -gap);

        Assert.True(run2.From > run1.To, "the replaced stretch is no run");

        var between = (run1.To + run2.From) / 2;
        var plan = SwapCarry.Plan(
            reading,
            HandWarped(
                clipStartBeat: 2,
                (run1.From + 10, (run1.From + 10) * 2),
                (between, between * 2)
            ),
            savedOver: null,
            sourceSeconds: seconds
        );

        Assert.Equal(CarryKind.Nothing, plan.Kind);
        Assert.Contains("marker 2", plan.WhyNot);
        Assert.Contains($"{run1.To:0.#}-{run2.From:0.#} s", plan.WhyNot);
    }

    /// <param name="replaced">Seconds after the insertion point swapped for noise, as long as before: a stretch of the file that is in no run.</param>
    private static async Task<(OffsetReading Reading, int Rate, double Seconds)> MeasuredAsync(
        int replaced = 0
    )
    {
        Assert.SkipUnless(File.Exists(Mix), "The library is not here.");

        var audio = await new FfmpegAudioDecoder().DecodeAsync(
            Mix,
            TestContext.Current.CancellationToken
        );

        Assert.SkipUnless(audio is not null, "ffmpeg cannot read the mix.");

        var mix = SourceOffsetPass.Mono(audio);
        var rate = audio.SampleRate;
        var cut = (int)(InsertedAt * rate);
        var noise = new Random(7).GetItems(new[] { -0.2f, 0.2f }, replaced * rate);
        var source = (float[])
            [.. mix[..cut], .. noise, .. new float[rate / 500], .. mix[(cut + noise.Length)..]];
        var reading = await Task.Run(
            () => OffsetMeasurer.Measure(mix, source, rate, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken
        );

        return (reading, rate, (double)source.Length / rate);
    }

    private static AnalysisFile HandWarped(
        double clipStartBeat,
        params (double Seconds, double Beat)[] markers
    ) =>
        new()
        {
            Audio = AudioAnalysis.FromSamples([.. Enumerable.Repeat(0.5f, 44_100)], 1, [], 3),
            Warp = new Warp
            {
                Markers =
                [
                    .. markers.Select(marker => new WarpMarker(marker.Seconds, marker.Beat)),
                ],
                TimeSignature = new(4, 4),
            },
            Clip = new Clip
            {
                LoopStart = clipStartBeat,
                LoopEnd = clipStartBeat + 8,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        };
}
