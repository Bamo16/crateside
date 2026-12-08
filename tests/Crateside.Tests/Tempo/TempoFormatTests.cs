using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Tempo;
using static Crateside.Tests.Ableton.WarpFixtures;

namespace Crateside.Tests.Tempo;

/// <summary>How each tempo state reads (handoff 13).</summary>
public sealed class TempoFormatTests
{
    [Theory]
    [InlineData(128, "128.00", "")]
    [InlineData(128.02, "128.02", "")]
    [InlineData(119.5, "119.50", "")]
    [InlineData(85.524, "85.52", "")]
    public void A_vouched_tempo_always_shows_two_decimals(double bpm, string text, string padding)
    {
        var shown = TempoFormat.Format(Warped(bpm));

        Assert.Equal((text, padding, false), (shown.Text, shown.Padding, shown.IsApproximate));
        Assert.Equal("from your warp", shown.Note);
        Assert.Null(shown.Flag);
    }

    [Fact]
    public void A_steady_warp_off_its_tempo_is_a_whole_number_and_says_how_far_and_which_way()
    {
        var shown = TempoFormat.Format(Warped(180, grid: new(null, 179.983, 23)));

        Assert.Equal(("180", false), (shown.Text, shown.IsApproximate));
        Assert.Equal("off its tempo · runs 0.017 fast · drifts 23 ms · from your warp", shown.Note);
        Assert.Null(shown.Flag);
        Assert.Equal("off its tempo", shown.Brief);
        Assert.Equal(OffMark.Filled, shown.Mark);
        Assert.Equal(
            "Your warp is typed at 180.00. The audio holds 179.983, so its grid falls 23 ms ahead by the end.",
            shown.Explanation
        );
    }

    [Fact]
    public void A_warp_off_by_under_ten_milliseconds_gets_a_hollow_mark_and_says_it_is_too_little_to_hear()
    {
        var shown = TempoFormat.Format(Warped(98, grid: new(null, 97.998, 4)));

        Assert.Equal(OffMark.Hollow, shown.Mark);
        Assert.Equal(
            "Your warp is typed at 98.00. The audio holds 97.998: 4 ms by the end, too little to hear.",
            shown.Explanation
        );
    }

    [Fact]
    public void A_slow_warp_says_its_grid_falls_behind()
    {
        var shown = TempoFormat.Format(Warped(125, grid: new(null, 125.017, -27)));

        Assert.Contains("falls 27 ms behind", shown.Explanation);
    }

    [Fact]
    public void A_warp_that_holds_but_a_tight_reading_disagrees_with_is_flagged_by_the_reading()
    {
        var shown = TempoFormat.Format(Warped(100, Tight(99.9817)));

        Assert.Equal("off its tempo · crateside reads 99.98 · from your warp", shown.Note);
        Assert.Null(shown.Flag);
        Assert.Equal(OffMark.None, shown.Mark);
        Assert.Equal("Your warp is typed at 100.00. crateside reads 99.98.", shown.Explanation);
    }

    [Theory]
    [InlineData(TrueUpReason.Steps, "steps in its grid · from your warp")]
    [InlineData(TrueUpReason.TooFewTransients, "grid not confirmed · from your warp")]
    [InlineData(TrueUpReason.DoesNotHold, "grid not confirmed · from your warp")]
    public void A_steady_warp_the_audio_gives_no_verdict_on_is_a_whole_number(
        TrueUpReason reason,
        string note
    )
    {
        var shown = TempoFormat.Format(Warped(100, grid: new(reason, null, 0)));

        Assert.Equal(("100", note), (shown.Text, shown.Note));
        Assert.Null(shown.Flag);
    }

    [Fact]
    public void A_warp_that_steps_says_where_to_put_the_marker_in_plain_words()
    {
        var shown = TempoFormat.Format(Warped(100, grid: new(TrueUpReason.Steps, null, 0)));

        Assert.Equal(
            "Your warp holds one tempo, but the beat shifts partway through. Add a warp marker in Live where it shifts.",
            shown.Explanation
        );
    }

    [Fact]
    public void A_tight_reading_is_vouched_and_says_so()
    {
        var shown = TempoFormat.Format(TrackTempo.Of(null, Tight(174.0004), null)!);

        Assert.Equal(
            ("174.00", "crateside's reading · steady to the hundredth"),
            (shown.Text, shown.Note)
        );
    }

    [Fact]
    public void A_steady_reading_that_is_not_vouched_is_a_whole_number_without_a_tilde_and_says_why()
    {
        var reading = new BeatReading { Bpm = 123.03, Windows = [123.0, 123.03, 123.06, 123.08] };
        var shown = TempoFormat.Format(TrackTempo.Of(null, reading, null)!);

        Assert.Equal(("123", false), (shown.Text, shown.IsApproximate));
        Assert.Equal("crateside's reading · windows disagree by ±0.04", shown.Note);
    }

    [Fact]
    public void A_drifting_reading_keeps_the_tilde_and_a_vouched_one_the_hundredths()
    {
        var drifting = new BeatReading { Bpm = 123, Windows = [120.0, 123, 126, 129] };

        Assert.Equal(("~123", true), Pair(TrackTempo.Of(null, drifting, null)!));
        Assert.Equal(("128.00", false), Pair(TrackTempo.Of(null, Tight(128), null)!));

        static (string, bool) Pair(TrackTempo tempo) =>
            (TempoFormat.Format(tempo).Text, TempoFormat.Format(tempo).IsApproximate);
    }

    [Fact]
    public void The_ledgers_estimate_is_a_whole_number_drawn_as_an_estimate()
    {
        var shown = TempoFormat.Format(TrackTempo.Of(null, null, 127.8)!);

        Assert.Equal(("128", false, true), (shown.Text, shown.IsApproximate, shown.IsEstimate));
        Assert.Equal("ledger's estimate · not read yet", shown.Note);
    }

    [Fact]
    public void A_drifting_warp_gives_its_range_rounded_outward_and_its_spread_as_a_whole_percent()
    {
        var warp = new WarpTempo(111.3, TempoShape.Drifting, 107.9, 113.7, [])
        {
            Windows = Timed(110.2, 111.0, 112.4),
        };
        var shown = TempoFormat.Format(TrackTempo.Of(warp, null, null)!);

        Assert.Equal("~111", shown.Text);
        Assert.Equal("drifts 110–113 · 2% · from your warp", shown.Note);
        Assert.Equal(new TempoFlag("drifts", "2%", Hover: "drifts 110–113 · 2%"), shown.Flag);
        Assert.Equal("drifts 110–113 · 2%", shown.Brief);
    }

    [Fact]
    public void A_drifting_reading_says_it_is_the_reading()
    {
        var reading = new BeatReading
        {
            Bpm = 92.1,
            Windows = [91.3, 91.6, 92.4, 93.8, 93.5, 92.2, 91.8, 92.0, 91.4],
        };

        Assert.Equal(
            "drifts 91–94 · 3% · crateside's reading",
            TempoFormat.Format(TrackTempo.Of(null, reading, null)!).Note
        );
    }

    [Fact]
    public void A_drifting_reading_whose_windows_hold_another_tempo_gives_no_range_beside_its_figure()
    {
        var reading = new BeatReading
        {
            Bpm = 206.29,
            Windows = [142.06, 71.05, 70.46, 71.64, 70.51, 141.51, 206.67, 207.21, 73.23],
        };

        var shown = TempoFormat.Format(TrackTempo.Of(null, reading, null)!);

        Assert.Equal(("~206", "drifts · crateside's reading"), (shown.Text, shown.Note));
        Assert.Equal(new TempoFlag("drifts"), shown.Flag);
    }

    [Fact]
    public void A_drift_under_one_percent_reads_as_less_than_one()
    {
        var warp = new WarpTempo(92.2, TempoShape.Drifting, 90.8, 93.5, [])
        {
            Windows = Timed(92.1, 92.4, 92.3),
        };

        Assert.Equal(
            new TempoFlag("drifts", "<1%", Hover: "drifts 92–93 · <1%"),
            TempoFormat.Format(TrackTempo.Of(warp, null, null)!).Flag
        );
    }

    [Fact]
    public void A_steady_warp_with_two_sections_is_2_tempos_and_its_hover_lists_them_longest_first()
    {
        // Travis Scott – SICKO MODE: 19 bars at 139.16, then 163 at 155.
        var shown = Labelled((19, 139.16), (163, 155));

        Assert.Equal(("155.00", false), (shown.Text, shown.IsApproximate));
        Assert.Equal(
            new TempoFlag("tempos", Count: 2, Hover: "155.00 for 163 bars · 139.16 for 19 bars"),
            shown.Flag
        );
        Assert.Equal("2 tempos · 155.00 for 163 bars, 139.16 for 19 · from your warp", shown.Note);
        Assert.Equal("2 tempos", shown.Brief);
    }

    [Fact]
    public void A_shorter_second_section_at_a_slower_tempo_is_still_2_tempos()
    {
        // Billie Eilish – bad guy: 135 for most of it, 120 for its last 19 bars.
        var shown = Labelled((75, 135), (19, 120));

        Assert.Equal("135.00", shown.Text);
        Assert.Equal(
            new TempoFlag("tempos", Count: 2, Hover: "135.00 for 75 bars · 120.00 for 19 bars"),
            shown.Flag
        );
    }

    [Fact]
    public void A_drifting_warp_with_two_sections_is_2_tempos_drifts_at_its_longest_sections_figure()
    {
        // Pink Floyd – Money: verses played around 120, a faster solo around 138.
        var shown = Labelled([.. Alternating(118, 122, 88), .. Alternating(136, 140, 98)]);

        Assert.Equal(("~138", true), (shown.Text, shown.IsApproximate));
        Assert.Equal(("tempos · drifts", 2), (shown.Flag?.Words, shown.Flag?.Count));
        Assert.Matches(
            @"^2 tempos · drifts · ~138 for 9\d bars, ~120 for 8\d · from your warp$",
            shown.Note
        );
    }

    [Fact]
    public void A_drift_that_moves_under_12_percent_is_one_tempo_and_says_how_far_it_wanders()
    {
        // The Cranberries – Zombie: speeds up from about 82 to about 88 and stays there.
        var shown = Labelled([.. Alternating(81, 83, 40), .. Alternating(87, 89, 80)]);

        Assert.Equal("~87", shown.Text);
        Assert.Equal(new TempoFlag("drifts", "7%", Hover: "drifts 81–88 · 7%"), shown.Flag);
    }

    [Fact]
    public void An_ending_that_slows_does_not_count_in_the_drift()
    {
        // Billy Joel – Piano Man: wanders about 6%, but its last four bars slow to half.
        var shown = Labelled([.. Wander(170, 180, 30), (4, 88)]);

        Assert.Equal(("drifts", "6%"), (shown.Flag?.Words, shown.Flag?.Spread));
    }

    [Fact]
    public void A_short_intro_at_another_tempo_gets_no_chip_and_is_named_in_the_note()
    {
        // Andromedik – Oblivion: an intro ramping up to the drop's 174.
        var shown = Labelled([.. Ramp(134, 157, 14), (116, 174)]);

        Assert.Equal("174.00", shown.Text);
        Assert.Null(shown.Flag);
        Assert.Matches(
            @"^steady · an? \d+-bar intro ramps up from ~1\d\d · from your warp$",
            shown.Note
        );
    }

    [Fact]
    public void Splices_of_one_tempo_get_no_chip_and_are_named_in_the_note()
    {
        // New Order – Blue Monday: one tempo, spliced at 130.41 and 130.83.
        var shown = Labelled((60, 130.57), (40, 130.41), (60, 130.57), (30, 130.83));

        Assert.Null(shown.Flag);
        Assert.Equal("steady · splices at 130.41 and 130.83 · from your warp", shown.Note);
    }

    [Fact]
    public void A_straight_warp_with_a_loose_stretch_partly_drifts_and_says_where()
    {
        // T & Sugah – TumDaDaDum: a looped break for its first 40 bars, straight 174 after.
        var shown = Labelled([.. Alternating(172, 176, 40), (140, 174)]);

        Assert.Equal("174.00", shown.Text);
        Assert.Equal(new TempoFlag("part drifts", Hover: "the first 40 bars drift"), shown.Flag);
        Assert.Equal("part drifts · the first 40 bars drift · from your warp", shown.Note);
    }

    [Fact]
    public void The_strip_brackets_each_section_and_says_when_a_tempo_returns()
    {
        var tempo = TrackTempo.Of(Of(Warp(1, (40, 114), (32, 101), (40, 114))), null, null)!;

        Assert.Equal(
            ["114.00 · 40 bars", "101.00 · 32 bars", "114.00 · 40 bars again"],
            TempoFormat.Brackets(tempo).Select(bracket => bracket.Label)
        );
        Assert.True(TempoFormat.HasStrip(tempo));
    }

    [Fact]
    public void A_steady_warp_at_one_tempo_has_no_strip() =>
        Assert.False(TempoFormat.HasStrip(TrackTempo.Of(Of(Warp(1, (100, 128))), null, null)!));

    [Theory]
    [InlineData(TempoSource.Warp, false, FigureTone.Warp)]
    [InlineData(TempoSource.Reading, true, FigureTone.YourTurn)]
    [InlineData(TempoSource.Reading, false, FigureTone.Dim)]
    [InlineData(TempoSource.Estimate, false, FigureTone.Dim)]
    public void The_colour_says_where_the_figure_comes_from(
        TempoSource source,
        bool yourTurn,
        FigureTone tone
    ) =>
        Assert.Equal(
            tone,
            TempoFormat.Tone(new TrackTempo { Source = source, Value = 128 }, yourTurn)
        );

    [Theory]
    [InlineData(128, "128", ".00")]
    [InlineData(128.02, "128.02", "")]
    [InlineData(119.5, "119.50", "")]
    public void A_00_tail_is_split_off_so_it_can_be_drawn_faint(
        double bpm,
        string head,
        string zeros
    )
    {
        var shown = TempoFormat.Format(Warped(bpm));

        Assert.Equal((head, zeros), (shown.Head, shown.Zeros));
    }

    private static FormattedTempo Labelled(params (int Bars, double Bpm)[] segments) =>
        TempoFormat.Format(TrackTempo.Of(Of(Warp(1, segments)), null, null)!);

    /// <summary>Four bars at each step from <paramref name="low"/> up to <paramref name="high"/> and back, over and over.</summary>
    private static (int Bars, double Bpm)[] Wander(double low, double high, int steps) =>
        [
            .. Enumerable
                .Range(0, steps)
                .Select(i => (4, low + (high - low) * Math.Abs(i % 10 - 5) / 5)),
        ];

    [Theory]
    [InlineData(new[] { 95.4, 127.6, 100 }, "95–128")]
    [InlineData(new[] { 119.5 }, "119.50")]
    [InlineData(new double[0], null)]
    public void A_range_is_rounded_outward_and_one_tempo_is_written_as_itself(
        double[] bpms,
        string? range
    ) => Assert.Equal(range, TempoFormat.Range(bpms.Select(bpm => Warped(bpm))));

    [Fact]
    public void Summaries_carry_no_marks()
    {
        Assert.Equal("124–127", TempoFormat.Bin(124, 127));
        Assert.Equal("128 ×61", TempoFormat.Peak(128, 61));
    }

    [Fact]
    public void A_strip_tick_gives_its_window_and_a_whole_approximate_tempo() =>
        Assert.Equal("2:30–2:38 · ~112", TempoFormat.Window(new TempoWindow(150, 157.6, 111.6)));

    [Fact]
    public void The_evidence_panel_puts_each_other_sources_relation_into_words()
    {
        var agreeing = Warped(128.002, Tight(128.001), estimate: 128);

        Assert.Equal(
            [
                ("crateside's reading", "128.00", "agrees", false),
                ("ledger's estimate", "128", "agrees", false),
            ],
            Lines(agreeing)
        );

        var reading = new BeatReading { Bpm = 123.03, Windows = [123.0, 123.03, 123.06, 123.09] };

        Assert.Equal(
            [
                ("Your warp", "—", "not warped yet", false),
                ("ledger's estimate", "104", "conflict", true),
            ],
            Lines(TrackTempo.Of(null, reading, 104)!)
        );
        Assert.Equal("two-thirds of it", Lines(TrackTempo.Of(null, Tight(92.1), 61.4)!)[1].Comment);
        Assert.Equal("half of it", Lines(TrackTempo.Of(null, Tight(174), 87)!)[1].Comment);
    }

    [Fact]
    public void Without_a_reading_the_panel_says_it_has_not_been_read() =>
        Assert.Contains(
            ("crateside's reading", "—", "not read yet", false),
            Lines(TrackTempo.Of(null, null, 128)!)
        );

    [Theory]
    [InlineData(119.5, 1, "126.61")]
    [InlineData(128, 0, "128.00")]
    public void A_shift_of_a_vouched_tempo_stays_vouched(double bpm, int semitones, string text) =>
        Assert.Equal(text, TempoFormat.Format(Warped(bpm).Shifted(semitones)).Text);

    [Fact]
    public void A_drifting_tracks_shifts_are_approximate_and_copy_without_the_tilde()
    {
        var warp = new WarpTempo(111.3, TempoShape.Drifting, 107.9, 113.7, [])
        {
            Windows = Timed(110.2, 112.4),
        };
        var shown = TempoFormat.Format(TrackTempo.Of(warp, null, null)!.Shifted(-1));

        Assert.Equal(("~105", "105"), (shown.Text, shown.Figure));
        Assert.Equal("Copied 105. The tempo drifts, so it's approximate.", shown.Copied);
        Assert.Equal("Copied 126.61", TempoFormat.Format(Warped(119.5).Shifted(1)).Copied);
    }

    private static List<(string Label, string Figure, string Comment, bool IsConflict)> Lines(
        TrackTempo tempo
    ) =>
        [
            .. TempoFormat
                .Others(tempo)
                .Select(line =>
                    (line.Label, line.Figure?.Text ?? "—", line.Comment, line.IsConflict)
                ),
        ];

    private static TrackTempo Warped(
        double bpm,
        BeatReading? reading = null,
        double? estimate = null,
        WarpGrid? grid = null
    ) =>
        TrackTempo.Of(
            new WarpTempo(bpm, TempoShape.Steady, bpm, bpm, [])
            {
                Grid = grid ?? new(TrueUpReason.WithinNoise, null, 0),
            },
            reading,
            estimate
        )!;

    private static BeatReading Tight(double bpm) =>
        new() { Bpm = bpm, Windows = [bpm, bpm, bpm, bpm] };

    /// <summary>Warp windows of about eight seconds each, one per tempo given.</summary>
    private static TempoWindow[] Timed(params double[] bpms) =>
        [.. bpms.Select((bpm, index) => new TempoWindow(index * 8, (index + 1) * 8, bpm))];
}
