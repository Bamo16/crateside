using Crateside.Core.Ableton;
using static Crateside.Tests.Ableton.WarpFixtures;

namespace Crateside.Tests.Ableton;

/// <summary>ADR 0116's sections and playing, on warps shaped like the library's own cases (brief 32).</summary>
public sealed class TempoSectionsTests
{
    [Fact]
    public void Two_steady_sections_2_percent_or_more_apart_are_two_tempos_longest_first()
    {
        var tempo = Of(Warp(1, (19, 139.16), (163, 155)));

        Assert.Equal(Playing.Steady, tempo.Sections.Playing);
        Assert.Equal([(155.0, 163), (139.16, 19)], Tempos(tempo));
        Assert.Equal(155, tempo.Bpm, 6);
    }

    [Fact]
    public void Steady_stretches_under_2_percent_apart_are_one_tempo_with_splices()
    {
        var tempo = Of(Warp(1, (60, 130.41), (60, 130.57), (40, 130.83)));

        Assert.Single(tempo.Sections.Tempos);
        Assert.Equal(Playing.Steady, tempo.Sections.Playing);
    }

    [Fact]
    public void A_section_returning_to_an_earlier_tempo_adds_its_bars_to_it()
    {
        var tempo = Of(Warp(1, (40, 114), (32, 101), (40, 114)));

        Assert.Equal([(114.0, 80), (101.0, 32)], Tempos(tempo));
        Assert.Equal([false, false, true], tempo.Sections.Parts.Select(part => part.Again));
    }

    [Fact]
    public void Drifting_sections_10_percent_or_more_apart_are_two_tempos()
    {
        var tempo = Of(Warp(1, [.. Alternating(118, 122, 88), .. Alternating(136, 140, 98)]));

        Assert.Equal(Playing.Drifts, tempo.Sections.Playing);
        Assert.Equal(2, tempo.Sections.Tempos.Count);
        Assert.All(tempo.Sections.Tempos, section => Assert.True(section.Drifts));
        Assert.InRange(tempo.Bpm, 136, 140);
    }

    [Fact]
    public void A_drift_that_moves_under_10_percent_stays_one_tempo()
    {
        // Speeds up from about 82 to about 88 and stays there.
        var tempo = Of(Warp(1, [.. Alternating(81, 83, 40), .. Alternating(87, 89, 80)]));

        Assert.Equal(Playing.Drifts, tempo.Sections.Playing);
        Assert.Single(tempo.Sections.Tempos);
    }

    [Fact]
    public void An_intro_under_16_bars_is_a_minor_part_not_a_tempo()
    {
        var tempo = Of(Warp(1, [.. Ramp(134, 157, 14), (116, 174)]));

        Assert.Single(tempo.Sections.Tempos);
        Assert.Equal(TempoPartKind.Minor, tempo.Sections.Parts[0].Kind);
        Assert.InRange(tempo.Sections.Parts[0].Bars, 1, 15);
        Assert.Equal(174, tempo.Bpm, 6);
    }

    [Fact]
    public void A_loose_stretch_of_16_bars_or_more_in_a_straight_warp_partly_drifts()
    {
        var tempo = Of(Warp(1, [.. Alternating(172, 176, 40), (140, 174)]));

        Assert.Equal(Playing.PartDrifts, tempo.Sections.Playing);
        Assert.Single(tempo.Sections.Tempos);
        Assert.Equal(
            (TempoPartKind.Drifting, 40),
            (tempo.Sections.Parts[0].Kind, tempo.Sections.Parts[0].Bars)
        );
        Assert.Equal(174, tempo.Bpm, 6);
    }

    [Fact]
    public void A_ramp_between_two_sections_is_not_drift()
    {
        var tempo = Of(Warp(1, [(64, 140), .. Ramp(138, 102, 20), (64, 100)]));

        Assert.Equal(Playing.Steady, tempo.Sections.Playing);
        Assert.Equal(2, tempo.Sections.Tempos.Count);
    }

    [Fact]
    public void Under_half_its_bars_straight_a_warp_drifts_even_with_a_straight_run()
    {
        // An eight-bar run caught by chance in a song played without a click.
        var tempo = Of(
            Warp(1, [.. Alternating(118, 122, 40), (8, 120), .. Alternating(118, 122, 40)])
        );

        Assert.Equal(TempoShape.MostlySteady, tempo.Shape);
        Assert.Equal(Playing.Drifts, tempo.Sections.Playing);
    }

    private static List<(double, int)> Tempos(WarpTempo tempo) =>
        [.. tempo.Sections.Tempos.Select(section => (Math.Round(section.Bpm, 2), section.Bars))];
}
