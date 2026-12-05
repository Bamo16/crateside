using Crateside.Core.Ableton;
using Crateside.Core.Tempo;
using Crateside.Core.Tracks;

namespace Crateside.Tests.Tracks;

public sealed class RowFlagsTests
{
    private static readonly TrackRow Plain = new() { TrackKey = "aaaaaaaaaaa", Title = "Plain" };

    private static readonly WarpTempo Drifting = new(111.3, TempoShape.Drifting, 107.9, 113.7, []);

    private static TrackRow Drifts(TrackRow row) =>
        row with
        {
            Samples = [new TrackSample { Label = "Instrumental - Full", Tempo = Drifting }],
        };

    private static TrackRow Everything =>
        Plain with
        {
            AuditNote = "stale",
            HasNearSilentVocal = true,
            AwaitingRename = 2,
            Samples =
            [
                new TrackSample
                {
                    Label = "Instrumental - Full",
                    Tempo = Drifting,
                    AutoWarp = true,
                },
            ],
        };

    [Fact]
    public void Red_flags_come_first_then_Auto_warp_then_the_tempo_flag()
    {
        var words = RowFlags.Of(Everything).Select(flag => flag.Words);

        Assert.Equal(
            ["stale key tags", "2 files not renamed", "vocals near-silent", "Auto warp", "drifts"],
            words
        );
    }

    [Fact]
    public void The_near_silent_explanation_is_left_out_of_the_notes_list_since_the_stem_list_draws_it()
    {
        var flags = RowFlags.Of(Everything);
        var notes = RowFlags.Notes(Everything);

        Assert.Contains(flags, flag => flag.Words is "vocals near-silent");
        Assert.DoesNotContain(notes, flag => flag.Words is "vocals near-silent");
        Assert.Equal(flags.Count - 1, notes.Count);
    }

    [Fact]
    public void The_tempo_chip_reads_as_the_tempo_format_words_it()
    {
        var expected = TempoFormat.Format(Drifts(Plain).Bpm!).Flag!;

        var flag = Assert.Single(RowFlags.Of(Drifts(Plain)));

        Assert.Equal(expected.Words, flag.Words);
        Assert.Equal(expected.Spread, flag.Spread);
        Assert.Equal("drifts 5%", flag.Text);
    }

    [Fact]
    public void A_row_with_four_flags_shows_one_and_a_plus_three_hover_lists_the_others()
    {
        var flags = RowFlags.Of(Everything);
        var rest = RowFlags.Rest(flags).Split('\n');

        Assert.Equal(5, flags.Count);
        Assert.Equal(4, rest.Length);
        Assert.StartsWith("2 files not renamed", rest[0]);
        Assert.StartsWith("vocals near-silent: ", rest[1]);
        Assert.StartsWith("Auto warp: ", rest[2]);
        Assert.StartsWith("drifts 5%: ", rest[3]);
    }

    [Fact]
    public void A_single_flag_has_nothing_in_its_plus_chip_hover()
    {
        Assert.Equal(string.Empty, RowFlags.Rest(RowFlags.Of(Drifts(Plain))));
    }

    [Fact]
    public void A_plain_row_has_no_flag_and_a_view_of_plain_rows_has_no_notes_column()
    {
        Assert.Empty(RowFlags.Of(Plain));
        Assert.False(RowFlags.AnyIn([Plain, Plain]));
        Assert.True(RowFlags.AnyIn([Plain, Drifts(Plain)]));
    }

    [Fact]
    public void A_name_still_pending_is_not_a_flag_on_the_row()
    {
        var row = Plain with { NameSource = TrackNameSource.Playlist };

        Assert.Empty(RowFlags.Of(row));
    }

    [Fact]
    public void Name_pending_and_the_Switch_to_Instrumental_button_are_in_Track_details_not_on_the_row()
    {
        var components = Path.Combine(Repository.Root(), "src", "Crateside", "Components");
        string Read(params string[] path) => File.ReadAllText(Path.Combine([components, .. path]));

        var row = Read("Pages", "Tracks.razor");

        Assert.DoesNotContain("name pending", row);
        Assert.DoesNotContain("Switch to Instrumental", row);
        Assert.Contains("name pending", Read("TrackFindings.razor"));
        Assert.Contains("Switch to Instrumental", Read("StemList.razor"));
    }
}
