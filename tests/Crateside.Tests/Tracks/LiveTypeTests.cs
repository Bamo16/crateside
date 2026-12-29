using AbleKit.Tags;
using Crateside.Core.Ableton;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;
using Crateside.Tests.Ableton;

namespace Crateside.Tests.Tracks;

/// <summary>A <c>Type</c> changed in Live is what crateside's pages go by (ADR 0131).</summary>
public sealed class LiveTypeTests
{
    private const string Stem = "Song (Vocal - Full).flac";
    private const string Root = @"C:\library";

    private static readonly string StemPath = Path.Combine(Root, Stem);

    [Fact]
    public void The_index_is_read_before_the_store() =>
        Assert.Equal(
            "Instrumental",
            LiveType.Of(StemPath, Tags(["Type|Instrumental"]), Tags(["Type|Vocal"]))
        );

    [Fact]
    public void A_type_replaced_in_Live_reads_as_the_new_one() =>
        Assert.Equal(
            "Instrumental",
            LiveType.Of(StemPath, null, Tags(["Type|Instrumental"], ["Type|Vocal"]))
        );

    [Fact]
    public void A_type_taken_off_in_Live_leaves_the_file_with_none()
    {
        var live = LiveType.Of(StemPath, null, Tags(["Key|A"], ["Type|Vocal"]));

        Assert.Null(LiveType.Or(live, "Vocal"));
    }

    [Fact]
    public void A_file_Live_says_nothing_about_goes_by_what_it_was_made_as() =>
        Assert.Equal("Vocal", LiveType.Or(LiveType.Of(StemPath, null, null), "Vocal"));

    [Theory]
    [InlineData("Instrumental")]
    [InlineData("")]
    public void A_vocal_stem_typed_otherwise_in_Live_is_not_listed_as_a_vocal(string live) =>
        Assert.Empty(VocalStem.Of(Row(Sample("Vocal - Full", live))));

    [Fact]
    public void A_stem_typed_Vocal_in_Live_is_listed_as_one() =>
        Assert.Equal(
            ["up|Instrumental - Full"],
            VocalStem.Of(Row(Sample("Instrumental - Full", "Vocal"))).Select(stem => stem.Stem)
        );

    private static FolderInfo Tags(string[] keywords, string[]? hidden = null) =>
        new(Root, [TestTags.Of(Stem, keywords, hidden)]);

    private static TrackSample Sample(string label, string live) =>
        new()
        {
            Label = label,
            Kind = StemKind.Preset,
            LiveType = live,
        };

    private static TrackRow Row(TrackSample sample) =>
        new()
        {
            TrackKey = "up",
            Title = "A - T",
            Plan = StemPlan.Default,
            Samples = [sample],
        };
}
