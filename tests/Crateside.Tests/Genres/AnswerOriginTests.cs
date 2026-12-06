using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Handoff;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;
using Crateside.Core.Vocals;

namespace Crateside.Tests.Genres;

/// <summary>The song page says where each value came from, and the page can correct it (#193).</summary>
public sealed class AnswerOriginTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);
    private readonly GenreStore _genres;
    private readonly FamiliarityStore _familiarity;
    private readonly VocalAnswerStore _vocals;

    public AnswerOriginTests()
    {
        _genres = new(_ledger);
        _familiarity = new(_ledger);
        _vocals = new(_ledger);
    }

    public void Dispose()
    {
        _ledger.Dispose();

        GC.SuppressFinalize(this);
    }

    private GenreRecord Genre(string song) => new GenreStore(_ledger).Read()[song];

    [Fact]
    public void A_page_choice_is_the_persons_call_and_a_live_one_is_set_in_live_per_genre()
    {
        _genres.Choose("song", "Pop");
        _genres.Choose("song", "Meme", AnswerOrigin.Live);

        var record = Genre("song");

        Assert.Equal(GenreOrigin.YourCall, record.OriginOf("Pop"));
        Assert.Equal(GenreOrigin.SetInLive, record.OriginOf("Meme"));
        Assert.Equal(AnswerOrigin.Live, record.Origins["Meme"]);
    }

    [Fact]
    public void The_two_origins_among_a_songs_genres_read_as_each_genres_own()
    {
        _genres.Hear("huey", new GenreHearing(["hip hop"], null), At);
        _genres.Choose("huey", "Meme");

        var record = Genre("huey");

        Assert.Equal(
            [("Hip Hop", "looked up"), ("Meme", "your call")],
            TagOrigins.GenreOrigins(record)
        );
        Assert.Equal("Hip Hop looked up · Meme your call", TagOrigins.GenreLine(record));
    }

    [Fact]
    public void One_origin_is_said_once_when_all_the_genres_agree()
    {
        _genres.Hear("song", new GenreHearing(["hip hop", "pop"], null), At);

        Assert.Equal("looked up", TagOrigins.GenreLine(Genre("song")));
    }

    [Fact]
    public void Each_pick_keeps_its_own_origin_and_a_removed_one_loses_it()
    {
        _genres.Choose("song", "Pop", AnswerOrigin.Live);
        _genres.Choose("song", "Funk");

        var record = Genre("song");

        Assert.Equal(["Pop", "Funk"], record.Genres);
        Assert.Equal(GenreOrigin.SetInLive, record.OriginOf("Pop"));
        Assert.Equal(GenreOrigin.YourCall, record.OriginOf("Funk"));

        _genres.Remove("song", "Pop");

        Assert.Equal(["Funk"], Genre("song").Origins.Keys);
    }

    [Fact]
    public void An_old_genre_row_with_no_origin_reads_as_the_persons_call()
    {
        _genres.Choose("song", "Pop");

        // Rows from before the origin was recorded carry none.
        var record = Genre("song") with
        {
            Origins = new Dictionary<string, AnswerOrigin>(),
        };

        Assert.Equal(GenreOrigin.YourCall, record.OriginOf("Pop"));
    }

    [Fact]
    public void Learned_from_the_artist_names_the_artist()
    {
        _genres.Hear("song", new GenreHearing(["soundtrack"], null), At);
        _genres.Learn("song", "Funk", "Daft Punk");

        Assert.Equal("from your answers for Daft Punk", TagOrigins.GenreLine(Genre("song")));
    }

    [Fact]
    public void A_page_removal_needs_no_live_removal_id_and_stays_removed()
    {
        _genres.Hear("oh boy", new GenreHearing(["hip hop", "pop"], null), At);
        _genres.Remove("oh boy", "Pop");

        var record = Genre("oh boy");

        Assert.Equal(["Hip Hop"], record.Genres);
        Assert.Equal(["Pop"], record.Removed);
        Assert.Empty(record.RemovalsSeen);

        // A later lookup does not bring it back.
        _genres.Hear("oh boy", new GenreHearing(["hip hop", "pop"], null), At.AddDays(1));

        Assert.Equal(["Hip Hop"], Genre("oh boy").Genres);
    }

    [Fact]
    public void Restoring_a_removed_genre_leaves_the_others_where_they_are()
    {
        _genres.Hear("oh boy", new GenreHearing(["hip hop", "pop"], null), At);
        _genres.Remove("oh boy", "Pop");
        _genres.Restore("oh boy", "Pop");

        var record = Genre("oh boy");

        Assert.Equal(["Hip Hop", "Pop"], record.Genres);
        Assert.Empty(record.Mine);
        Assert.Empty(record.Removed);
    }

    [Fact]
    public void Restoring_a_genre_the_sources_no_longer_give_chooses_it()
    {
        _genres.Choose("song", "Funk");
        _genres.Remove("song", "Funk");
        _genres.Restore("song", "Funk");

        var record = Genre("song");

        Assert.Equal(["Funk"], record.Genres);
        Assert.Equal(GenreOrigin.YourCall, record.OriginOf("Funk"));
    }

    [Fact]
    public void Removing_his_own_pick_lets_crateside_show_again()
    {
        _genres.Hear("song", new GenreHearing(["hip hop"], null), At);
        _genres.Choose("song", "Pop");
        _genres.Remove("song", "Pop");

        var record = Genre("song");

        Assert.Equal(["Hip Hop"], record.Genres);
        Assert.Equal(GenreOrigin.LookedUp, record.OriginOf("Hip Hop"));
    }

    [Fact]
    public void A_live_removal_still_takes_its_removal_id_and_the_genre_reads_as_removed()
    {
        _genres.Hear("song", new GenreHearing(["pop"], null), At);
        _genres.Reject("song", "Pop", "stem|Genres|Pop");

        var record = Genre("song");

        Assert.Empty(record.Genres);
        Assert.Equal(["stem|Genres|Pop"], record.RemovalsSeen);
        Assert.Equal("you removed it", TagOrigins.GenreReason(record));
    }

    [Theory]
    [InlineData("hip hop", "Hip Hop")]
    [InlineData("HIP HOP", "Hip Hop")]
    [InlineData("r&b", "R&B")]
    [InlineData("Meme", "Meme")]
    public void Typing_one_of_the_29_picks_it_without_regard_to_case(string typed, string kept)
    {
        _genres.Choose("song", typed);

        Assert.Equal([kept], Genre("song").Mine);
        Assert.Equal(GenreVocabulary.IsGenre(kept), Genre("song").IsTheUsersAnswer);
    }

    [Fact]
    public void His_own_names_on_other_songs_are_offered_once_each()
    {
        _genres.Choose("a", "Meme");
        _genres.Choose("b", "meme");
        _genres.Choose("b", "Nightcore");
        _genres.Choose("c", "Pop");

        Assert.Equal(["Meme", "Nightcore"], _genres.OwnNames());
    }

    [Theory]
    [InlineData("Rap | Hip Hop")]
    [InlineData(" Meme")]
    [InlineData("Meme ")]
    public void A_name_that_cannot_be_a_genre_is_refused(string name) =>
        Assert.Throws<ArgumentException>(() => _genres.Choose("song", name));

    [Fact]
    public void The_reasons_for_no_genre_are_said_in_the_designs_words()
    {
        Assert.Equal("Not looked up yet", TagOrigins.GenreReason(null));
        Assert.Equal(
            "the sources know nothing of it",
            TagOrigins.GenreReason(new GenreRecord { Song = "s", LookedUpAt = At })
        );
        Assert.Equal(
            "none of the 29 fits Soundtrack, score",
            TagOrigins.GenreReason(
                new GenreRecord
                {
                    Song = "s",
                    LookedUpAt = At,
                    Heard = ["Soundtrack", "score"],
                }
            )
        );
    }

    [Fact]
    public void Live_answers_record_live_and_the_page_records_page()
    {
        var answers = new LiveAnswers(_genres, _familiarity, _vocals);

        _familiarity.Measure("song", new FamiliarityReading(10, 0, null), At, 1);
        _familiarity.MarkTagged([("song", "Obscure")]);
        _genres.Choose("song", "Pop");

        answers.Record([
            new LiveEdit("song", "up|Vocal - Full", "Genres|Meme", Removed: false),
            new LiveEdit("song", "up|Vocal - Full", "Familiarity|Niche", Removed: false),
            new LiveEdit("song", "up|Vocal - Full", "Type|Vocal|Lead", Removed: false),
        ]);

        Assert.Equal(GenreOrigin.YourCall, Genre("song").OriginOf("Pop"));
        Assert.Equal(GenreOrigin.SetInLive, Genre("song").OriginOf("Meme"));
        Assert.Equal(
            FamiliarityOrigin.SetInLive,
            new FamiliarityStore(_ledger).Read()["song"].Origin
        );
        Assert.Equal(
            new VocalAnswer("Lead", AnswerOrigin.Live),
            new VocalAnswerStore(_ledger).ReadAnswers()["up|Vocal - Full"]
        );
    }

    [Fact]
    public void Familiarity_reads_looked_up_until_the_person_settles_it()
    {
        _familiarity.Measure("song", new FamiliarityReading(5_000, 0, null), At, 1);

        Assert.Equal(FamiliarityOrigin.LookedUp, Familiarity("song").Origin);

        _familiarity.Settle("song", "Mainstream");

        Assert.Equal(FamiliarityOrigin.YourCall, Familiarity("song").Origin);
        Assert.Equal("your call", TagOrigins.FamiliarityWords(Familiarity("song")));

        _familiarity.Settle("song", "Obscure", AnswerOrigin.Live);

        Assert.Equal(FamiliarityOrigin.SetInLive, Familiarity("song").Origin);
    }

    [Fact]
    public void A_familiarity_taken_off_in_live_has_no_value_and_says_so()
    {
        _familiarity.Measure("song", new FamiliarityReading(5_000, 0, null), At, 1);
        _familiarity.Reject("song", "Niche", "stem|Familiarity|Niche");

        var record = Familiarity("song");

        Assert.Null(record.Written);
        Assert.Null(record.Origin);
        Assert.Equal("you removed it", TagOrigins.FamiliarityWords(record));
        Assert.Equal("Not looked up yet", TagOrigins.FamiliarityWords(null));
    }

    private FamiliarityRecord Familiarity(string song) =>
        new FamiliarityStore(_ledger).Read()[song];

    [Fact]
    public void A_vocal_answer_keeps_where_it_was_given_and_clears()
    {
        _vocals.Settle("up|Vocal - Full", "Lead");
        _vocals.Settle("up|Vocal - Balanced", "Sparse", AnswerOrigin.Live);

        var answers = new VocalAnswerStore(_ledger).ReadAnswers();

        Assert.Equal(new VocalAnswer("Lead", AnswerOrigin.Page), answers["up|Vocal - Full"]);
        Assert.Equal(new VocalAnswer("Sparse", AnswerOrigin.Live), answers["up|Vocal - Balanced"]);
        Assert.Equal("Lead", _vocals.Read()["up|Vocal - Full"]);
        Assert.Equal("your call", TagOrigins.Word(AnswerOrigin.Page));
        Assert.Equal("your call", TagOrigins.Word((AnswerOrigin?)null));
        Assert.Equal("set in Live", TagOrigins.Word(AnswerOrigin.Live));

        _vocals.Clear("up|Vocal - Full");

        Assert.DoesNotContain("up|Vocal - Full", new VocalAnswerStore(_ledger).Read().Keys);
    }

    [Fact]
    public void A_track_lists_its_vocal_stems_in_plan_order_with_acappellas_last()
    {
        var row = new TrackRow
        {
            TrackKey = "up",
            Title = "Song",
            Plan = new StemPlan
            {
                Presets = ["vocal_balanced", "instrumental_full", "vocal_full"],
                AddedSources =
                [
                    new AddedSource
                    {
                        TrackKey = "ac1",
                        Label = "Acappella",
                        Type = SampleType.Vocal,
                    },
                    new AddedSource
                    {
                        TrackKey = "ac2",
                        Label = "Studio",
                        Type = SampleType.Vocal,
                    },
                ],
            },
            Samples =
            [
                new TrackSample
                {
                    Label = "Vocal - Full",
                    Kind = StemKind.Preset,
                    PresetId = "vocal_full",
                },
                new TrackSample
                {
                    Label = "Instrumental - Full",
                    Kind = StemKind.Preset,
                    PresetId = "instrumental_full",
                },
                new TrackSample
                {
                    Label = "Vocal - Balanced",
                    Kind = StemKind.Preset,
                    PresetId = "vocal_balanced",
                },
            ],
        };

        Assert.Equal(
            [
                ("Balanced", "up|Vocal - Balanced"),
                ("Full", "up|Vocal - Full"),
                ("Acappella", "ac1|Acappella"),
                ("Acappella 2", "ac2|Studio"),
            ],
            VocalStem.Of(row).Select(stem => (stem.Name, stem.Stem))
        );
    }
}
