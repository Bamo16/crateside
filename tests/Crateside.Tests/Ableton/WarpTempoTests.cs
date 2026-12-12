using AbleKit.Analysis;
using Crateside.Core.Ableton;
using static Crateside.Tests.Ableton.WarpFixtures;

namespace Crateside.Tests.Ableton;

/// <summary>ADR 0038's rule on warps built from stretches of bars at a tempo.</summary>
public sealed class WarpTempoTests
{
    [Fact]
    public void A_single_marker_is_steady_at_its_exact_tempo()
    {
        var tempo = Of(Warp(1, (200, 128.02)));

        Assert.Equal(TempoShape.Steady, tempo.Shape);
        Assert.Equal(128.02, tempo.Bpm, 6);
    }

    [Fact]
    public void The_bpm_is_the_stable_tempo_that_holds_for_the_most_bars()
    {
        var tempo = Of(Warp(1, (90, 180), (24, 132), (80, 180)));

        Assert.Equal(TempoShape.MostlySteady, tempo.Shape);
        Assert.Equal(180, tempo.Bpm, 6);
        Assert.Equal([180, 132], tempo.Stable.Select(stable => Math.Round(stable.Bpm, 3)));
        Assert.Equal(24, tempo.Stable[1].Bars);
    }

    [Fact]
    public void Without_a_run_of_eight_bars_the_warp_is_drifting_and_keeps_its_range()
    {
        var tempo = Of(Warp(1, Alternating(90, 94, 40)));

        Assert.Equal(TempoShape.Drifting, tempo.Shape);
        Assert.Equal(92, tempo.Bpm, 6);
        Assert.Equal((90, 94), (Math.Round(tempo.Low, 6), Math.Round(tempo.High, 6)));
    }

    [Fact]
    public void A_run_of_silence_is_not_a_stable_tempo()
    {
        var segments = Alternating(168, 172, 40).Append((30, 131.9)).ToArray();
        var silentFrom = Seconds(Alternating(168, 172, 40));

        var tempo = Of(Warp(1, segments) with { Overview = Silent(from: silentFrom) });

        Assert.Equal(TempoShape.Drifting, tempo.Shape);
        Assert.Equal(170, tempo.Bpm, 6);
    }

    [Fact]
    public void A_run_takes_the_tempo_most_of_its_bars_hold()
    {
        // Two bars a hair off at the start fit the same line within 3 ms but would pull a fitted
        // tempo away from the 174 every other bar holds.
        var tempo = Of(Warp(1, (1, 174.3), (1, 173.7), (100, 174)));

        Assert.Equal(174, tempo.Bpm, 6);
    }

    [Fact]
    public void Only_the_default_clip_counts()
    {
        // A 145 intro before verse 1, which starts at bar 9.
        var tempo = Of(Warp(9, (8, 145), (100, 105)));

        Assert.Equal(TempoShape.Steady, tempo.Shape);
        Assert.Equal(105, tempo.Bpm, 6);
    }

    [Fact]
    public void A_warp_with_no_analysisdefault_clip_has_no_tempo()
    {
        var saved = Warp(1, (100, 120));
        var unsaved = new AnalysisFile
        {
            Warp = saved.Warp,
            Audio = new AudioAnalysis { Overview = Overview([0.5f]), HeadTable = [] },
            IsDefaultClipSaved = false,
        };

        Assert.Null(WarpTempo.Of(unsaved, SampleRate));
    }

    [Theory]
    [InlineData(7, 4, "7/4")]
    [InlineData(6, 8, "6/8")]
    [InlineData(13, 8, "13/8")]
    [InlineData(4, 4, null)]
    public void A_sidecar_time_signature_other_than_four_four_is_the_meter(
        int numerator,
        int denominator,
        string? expected
    )
    {
        var saved = Warp(1, (100, 120));
        var analysis = new AnalysisFile
        {
            Warp = saved.Warp with { TimeSignature = new(numerator, denominator) },
            Audio = new AudioAnalysis
            {
                Overview = saved.Overview ?? Overview([0.5f]),
                HeadTable = [],
            },
            Clip = new Clip
            {
                LoopStart = saved.Clip.Start,
                LoopEnd = saved.Clip.End,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        };

        Assert.Equal(expected, WarpTempo.Of(analysis, SampleRate)?.Meter);
    }

    [Fact]
    public void Windows_are_four_bars_from_the_bar_lines()
    {
        var tempo = Of(Warp(1, (8, 120), (8, 124)));

        Assert.Equal(
            [120, 120, 124, 124],
            tempo.Windows.Select(window => Math.Round(window.Bpm, 6))
        );
        Assert.Equal((8, 16), (tempo.Windows[1].Start, tempo.Windows[1].End));
    }

    [Fact]
    public void A_silent_stretch_has_no_window()
    {
        var segments = new[] { (16, 120.0), (16, 120.0) };

        var tempo = Of(Warp(1, segments) with { Overview = Silent(Seconds(segments) / 2) });

        Assert.Equal([0, 8, 16, 24], tempo.Windows.Select(window => Math.Round(window.Start, 6)));
    }
}
