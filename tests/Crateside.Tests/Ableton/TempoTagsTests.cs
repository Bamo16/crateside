using Crateside.Core.Ableton;

namespace Crateside.Tests.Ableton;

public sealed class TempoTagsTests
{
    [Fact]
    public void Six_bands_by_default_named_with_the_other_octave_tracks_reach()
    {
        Assert.Equal(6, TempoTags.DefaultBands);
        Assert.Equal(
            ["≈85 (170)", "≈95 (190)", "≈107 (214)", "≈120 (60)", "≈135 (67)", "≈151 (76)"],
            TempoTags.Names(TempoTags.DefaultBands)
        );
    }

    [Fact]
    public void Twelve_bands_keep_the_centres_they_had()
    {
        Assert.Equal(
            [
                "≈82 (165)",
                "≈87 (174)",
                "≈92 (185)",
                "≈98 (196)",
                "≈104 (207)",
                "≈110 (220)",
                "≈116 (58)",
                "≈123 (62)",
                "≈131 (65)",
                "≈138 (69)",
                "≈147 (73)",
                "≈155 (78)",
            ],
            TempoTags.Names(12)
        );
    }

    [Theory]
    // DnB folds down an octave to sit beside hip hop.
    [InlineData(174, new[] { "Tempo|≈85 (170)", "Tempo|≈95 (190)" })]
    [InlineData(87, new[] { "Tempo|≈85 (170)", "Tempo|≈95 (190)" })]
    // A slow tempo folds up.
    [InlineData(60, new[] { "Tempo|≈120 (60)", "Tempo|≈135 (67)" })]
    [InlineData(120, new[] { "Tempo|≈120 (60)", "Tempo|≈135 (67)" })]
    [InlineData(128, new[] { "Tempo|≈120 (60)", "Tempo|≈135 (67)" })]
    [InlineData(100, new[] { "Tempo|≈95 (190)", "Tempo|≈107 (214)" })]
    [InlineData(198, new[] { "Tempo|≈95 (190)", "Tempo|≈107 (214)" })]
    public void A_tempo_folds_into_one_octave_and_takes_its_two_nearest_bands(
        double bpm,
        string[] expected
    ) => Assert.Equal(expected, TempoTags.For(bpm));

    [Theory]
    [InlineData(174, 12, new[] { "Tempo|≈82 (165)", "Tempo|≈87 (174)" })]
    [InlineData(174, 4, new[] { "Tempo|≈87 (174)", "Tempo|≈147 (73)" })]
    [InlineData(174, 8, new[] { "Tempo|≈84 (167)", "Tempo|≈91 (182)" })]
    public void The_count_decides_the_bands(double bpm, int bands, string[] expected) =>
        Assert.Equal(expected, TempoTags.For(bpm, bands));

    [Fact]
    public void A_count_settings_does_not_offer_falls_back_to_the_default()
    {
        Assert.Equal(TempoTags.For(174), TempoTags.For(174, bands: 5));
        Assert.Equal(TempoTags.DefaultBands, TempoTags.Valid(0));
    }

    [Fact]
    public void A_tempo_at_the_top_of_the_octave_wraps_to_the_bottom_band()
    {
        // 158 is nearest the 151 centre, then the next one up, which is the first band again.
        Assert.Equal(["Tempo|≈85 (170)", "Tempo|≈151 (76)"], TempoTags.For(158));
        Assert.Equal(TempoTags.For(158), TempoTags.For(79));
    }

    [Fact]
    public void Either_side_of_a_band_centre_a_file_keeps_one_tag_in_common()
    {
        // The pair changes as a tempo passes the 95 centre (95.14); the 95 tag spans the change.
        var below = TempoTags.For(95.0);
        var above = TempoTags.For(95.3);

        Assert.NotEqual(below, above);
        Assert.Single(below.Intersect(above));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(12)]
    public void Every_tempo_gets_exactly_two_tags_the_writer_knows(int bands)
    {
        var tags = Enumerable
            .Range(300, 1500)
            .Select(tenths => TempoTags.For(tenths / 10.0, bands))
            .ToList();

        Assert.All(tags, pair => Assert.Equal(2, pair.Distinct().Count()));
        Assert.All(
            tags.SelectMany(pair => pair),
            tag => Assert.True(CratesideKeywords.IsKnown(tag))
        );
        Assert.Equal(bands, tags.SelectMany(pair => pair).Distinct().Count());
    }

    [Fact]
    public void A_stray_tempo_tag_is_replaced_from_the_warp()
    {
        var bag = TempoTags.Reconcile(
            ["Key|A", "Key|Minor", "Tempo|≈151 (76)", "Type|Vocal"],
            Tempo(174)
        );

        Assert.Equal(
            ["Key|A", "Key|Minor", "Type|Vocal", "Tempo|≈85 (170)", "Tempo|≈95 (190)"],
            bag
        );
    }

    [Fact]
    public void Tags_of_the_old_name_or_another_count_are_replaced_not_kept_beside_the_new()
    {
        var bag = TempoTags.Reconcile(
            ["Key|A", "Key|Minor", "Tempo|≈82 · 165", "Tempo|≈87 · 174", "Tempo|≈84 (167)"],
            Tempo(174),
            bands: 4
        );

        Assert.Equal(["Key|A", "Key|Minor", "Tempo|≈87 (174)", "Tempo|≈147 (73)"], bag);
    }

    [Fact]
    public void A_file_with_no_warp_ends_with_no_tempo_tag()
    {
        Assert.Equal(
            ["Key|A", "Key|Minor"],
            TempoTags.Reconcile(["Key|A", "Key|Minor", "Tempo|≈87 (174)"], tempo: null)
        );
    }

    [Fact]
    public void A_bag_with_no_whole_key_is_left_as_it_is()
    {
        string[] bag = ["Key|D", "Tempo|≈87 (174)"];

        Assert.Equal(bag, TempoTags.Reconcile(bag, Tempo(120)));
    }

    [Theory]
    [InlineData("Tempo|≈85 (170)", true)]
    [InlineData("Tempo|≈155 (78)", true)]
    [InlineData("Tempo|≈87 (174)", true)]
    // The name #242 wrote, which a backing pass replaces.
    [InlineData("Tempo|≈87 · 174", false)]
    [InlineData("Tempo|≈87", false)]
    [InlineData("Tempo|174", false)]
    public void The_writer_knows_exactly_the_names_of_the_offered_counts(
        string keyword,
        bool known
    ) => Assert.Equal(known, CratesideKeywords.IsKnown(keyword));

    private static WarpTempo Tempo(double bpm) => new(bpm, TempoShape.Steady, bpm, bpm, []);
}
