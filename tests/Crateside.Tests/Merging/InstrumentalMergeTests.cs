using Crateside.Core.Merging;

namespace Crateside.Tests.Merging;

/// <summary>ADR 0125's arithmetic on a synthetic track whose gaps, gain and bleed are known.</summary>
public sealed class InstrumentalMergeTests
{
    private const int Rate = MergeLines.SampleRate;
    private const int Channels = 2;
    private const double GainDb = 3.5;
    private static readonly double Gain = Math.Pow(10, GainDb / 20);

    /// <summary>One gap too short to merge, two that merge; the second holds a 1 kHz tone in the source only.</summary>
    private static readonly (double Start, double End)[] Gaps = [(3, 4.5), (7, 10), (13, 17)];

    private static readonly (double Start, double End) BleedGap = (13, 17);

    [Fact]
    public void The_stretches_are_the_long_gaps_less_the_trim_to_one_frame()
    {
        var plan = Plan(Track());

        Assert.Equal(2, plan.Stretches.Count);
        AssertSpan(plan.Stretches[0].Span, 7.1, 9.9);
        AssertSpan(plan.Stretches[1].Span, 13.1, 16.9);
    }

    [Fact]
    public void The_gain_is_the_one_the_source_was_built_with()
    {
        var plan = Plan(Track());

        Assert.InRange(plan.GainDb, GainDb - 0.01, GainDb + 0.01);
    }

    [Fact]
    public void Only_the_bleed_gap_flags()
    {
        var plan = Plan(Track());

        Assert.Equal(MergeOutcome.Ready, plan.Outcome);
        Assert.Equal([false, true], plan.Stretches.Select(stretch => stretch.Flagged));
        Assert.True(plan.Stretches[0].WorstDb < -90, $"{plan.Stretches[0].WorstDb}");
    }

    [Fact]
    public void A_merge_with_the_bleed_kept_out_nulls_against_an_independent_build()
    {
        var track = Track();
        var plan = Plan(track);
        var taking = InstrumentalMerge.Taking(
            plan,
            [new MergeChoice(plan.Stretches[1].Start, Source: false)]
        )!;

        var merged = InstrumentalMerge.Build(
            track.Source,
            track.Instrumental,
            Channels,
            plan.Gain,
            taking.Select(stretch => stretch.Span)
        );
        var expected = Expected(track, Gain, (7.1, 9.9));

        Assert.True(Db(merged, expected) < -90, $"{Db(merged, expected):0.0} dB");
    }

    [Fact]
    public void A_flag_with_no_choice_holds_the_merge()
    {
        var plan = Plan(Track());

        Assert.Null(InstrumentalMerge.Taking(plan, []));
    }

    [Fact]
    public void A_track_whose_vocal_never_rests_has_nothing_to_merge() =>
        Assert.Equal(MergeOutcome.NothingToMerge, Plan(Track(gaps: [])).Outcome);

    [Fact]
    public void A_track_with_no_bleed_has_nothing_to_restore() =>
        Assert.Equal(MergeOutcome.NothingToRestore, Plan(Track(bleed: false)).Outcome);

    [Fact]
    public void Stems_shifted_off_the_source_do_not_line_up() =>
        Assert.Equal(MergeOutcome.DoesNotLineUp, Plan(Track(shift: 100)).Outcome);

    [Fact]
    public void What_the_source_adds_is_the_bleed_alone_at_minus_6_dBFS()
    {
        var track = Track();
        var plan = Plan(track);
        var adds = InstrumentalMerge.WhatTheSourceAdds(
            track.Source,
            track.Instrumental,
            Channels,
            plan
        );
        var peak = adds.Max(Math.Abs);

        Assert.InRange(20 * Math.Log10(peak), -6.01, -5.99);
        Assert.All(adds.Take(12 * Rate * Channels), sample => Assert.Equal(0, sample));
    }

    private sealed record Synthetic(float[] Source, float[] Instrumental, float[] Vocal);

    private static MergePlan Plan(Synthetic track) =>
        MergePlan.Of(
            MergePlan.Mono(track.Source, Channels),
            MergePlan.Mono(track.Instrumental, Channels),
            MergePlan.Mono(track.Vocal, Channels)
        );

    /// <summary>20 s of stereo: noise and a 220 Hz tone for the instrumental, noise for the vocal outside its gaps.</summary>
    private static Synthetic Track(
        (double Start, double End)[]? gaps = null,
        bool bleed = true,
        int shift = 0
    )
    {
        gaps ??= Gaps;

        const int frames = 20 * Rate;
        var random = new Random(39);
        var instrumental = new float[(frames + shift) * Channels];
        var vocal = new float[(frames + shift) * Channels];

        for (var frame = 0; frame < frames + shift; frame++)
        {
            var seconds = (double)frame / Rate;
            var resting = gaps.Any(gap => seconds >= gap.Start && seconds < gap.End);

            for (var channel = 0; channel < Channels; channel++)
            {
                var i = (frame * Channels) + channel;

                instrumental[i] = (float)(
                    (0.1 * Noise(random)) + (0.05 * Math.Sin(2 * Math.PI * 220 * seconds))
                );
                vocal[i] = resting ? 0 : (float)(0.1 * Noise(random));
            }
        }

        var source = new float[frames * Channels];

        for (var i = 0; i < source.Length; i++)
        {
            var seconds = (double)(i / Channels) / Rate;
            var tone =
                bleed && seconds >= BleedGap.Start && seconds < BleedGap.End
                    ? 0.08 * Math.Sin(2 * Math.PI * 1000 * seconds)
                    : 0;

            source[i] = (float)((Gain * instrumental[i]) + vocal[i] + tone);
        }

        return shift is 0
            ? new Synthetic(source, instrumental, vocal)
            : new Synthetic(
                source,
                instrumental[(shift * Channels)..],
                vocal[(shift * Channels)..]
            );
    }

    private static double Noise(Random random) => (random.NextDouble() * 2) - 1;

    /// <summary>The merge worked out sample by sample: the source over the gain inside the span, faded in and out over 50 ms.</summary>
    private static float[] Expected(Synthetic track, double gain, (double Start, double End) span)
    {
        var expected = (float[])track.Instrumental.Clone();
        var start = (int)Math.Round(span.Start * Rate);
        var end = (int)Math.Round(span.End * Rate);
        var fade = Rate / 20;

        for (var frame = start; frame < end; frame++)
        {
            var weight = Math.Min(1.0, Math.Min(frame - start, end - 1 - frame) / (double)fade);

            for (var channel = 0; channel < Channels; channel++)
            {
                var i = (frame * Channels) + channel;

                expected[i] = (float)(
                    (track.Instrumental[i] * (1 - weight)) + (track.Source[i] / gain * weight)
                );
            }
        }

        return expected;
    }

    private static double Db(float[] actual, float[] expected)
    {
        double residual = 0,
            whole = 0;

        for (var i = 0; i < expected.Length; i++)
        {
            residual += Math.Pow(actual[i] - expected[i], 2);
            whole += Math.Pow(expected[i], 2);
        }

        return 10 * Math.Log10(Math.Max(residual, 1e-300) / whole);
    }

    private static void AssertSpan(SampleSpan span, double start, double end)
    {
        Assert.InRange(
            span.Start,
            (start * Rate) - MergeLines.FrameSamples,
            (start * Rate) + MergeLines.FrameSamples
        );
        Assert.InRange(
            span.End,
            (end * Rate) - MergeLines.FrameSamples,
            (end * Rate) + MergeLines.FrameSamples
        );
    }
}
