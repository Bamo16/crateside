using System.Text.Json;
using Crateside.Core.MusicBrainz;

namespace Crateside.Tests.MusicBrainz;

public sealed class RecordingMatcherTests
{
    private static JsonElement AroundTheWorld() =>
        Fixture("recording-search-around-the-world.json");

    private static JsonElement Fixture(string name) =>
        JsonElement.Parse(
            File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "MusicBrainz", name)
            )
        );

    private static JsonElement Search(string recordings) =>
        JsonElement.Parse($$"""{ "recordings": [ {{recordings}} ] }""");

    [Fact]
    public void Of_several_hits_scoring_100_the_one_at_the_files_length_is_picked()
    {
        var match = RecordingMatcher.Pick(AroundTheWorld(), TimeSpan.FromSeconds(240.5));

        Assert.Equal("de0c999d-ddd0-494b-8a52-463333df64fd", match!.RecordingId);
        Assert.Equal(1999, match.Year);
        Assert.Equal("Album", match.Release!.Type);
    }

    [Fact]
    public void A_hit_with_no_length_is_never_picked()
    {
        var search = Search(
            """{ "id": "no-length", "score": 100, "first-release-date": "2006-10-02" }"""
        );

        Assert.Null(RecordingMatcher.Pick(search, TimeSpan.FromSeconds(200)));
    }

    [Fact]
    public void A_file_that_is_half_the_length_of_the_only_hit_matches_nothing()
    {
        Assert.Null(RecordingMatcher.Pick(AroundTheWorld(), TimeSpan.FromSeconds(122)));
    }

    [Fact]
    public void A_hit_three_seconds_away_matches_and_one_four_seconds_away_does_not()
    {
        var search = Search("""{ "id": "r", "score": 90, "length": 200000 }""");

        Assert.NotNull(RecordingMatcher.Pick(search, TimeSpan.FromSeconds(203)));
        Assert.Null(RecordingMatcher.Pick(search, TimeSpan.FromSeconds(204)));
    }

    [Fact]
    public void The_highest_score_among_the_hits_at_the_right_length_wins()
    {
        var search = Search(
            """
            { "id": "low", "score": 80, "length": 200000 },
            { "id": "high", "score": 100, "length": 201500 }
            """
        );

        Assert.Equal("high", RecordingMatcher.Pick(search, TimeSpan.FromSeconds(200))!.RecordingId);
    }

    [Fact]
    public void The_release_is_the_earliest_official_album_before_a_compilation_or_a_bootleg()
    {
        var search = Search(
            """
            {
              "id": "r", "score": 100, "length": 200000, "first-release-date": "1993-05-01",
              "releases": [
                { "id": "bootleg", "status": "Bootleg", "date": "1992",
                  "release-group": { "primary-type": "Album" } },
                { "id": "compilation", "status": "Official", "date": "1994",
                  "release-group": { "primary-type": "Album", "secondary-types": ["Compilation"] } },
                { "id": "reissue", "status": "Official", "date": "2005",
                  "release-group": { "primary-type": "Album" } },
                { "id": "original", "status": "Official", "date": "1995",
                  "release-group": { "primary-type": "Single" } }
              ]
            }
            """
        );

        var match = RecordingMatcher.Pick(search, TimeSpan.FromSeconds(200))!;

        Assert.Equal("original", match.Release!.Id);
        Assert.Equal(1993, match.Year);
    }

    [Fact]
    public void A_later_mix_of_a_song_is_dated_and_labelled_by_the_songs_first_album_or_single()
    {
        var mix = RecordingMatcher.Pick(
            Fixture("recording-search-bohemian-rhapsody.json"),
            TimeSpan.FromSeconds(356)
        )!;

        Assert.Equal("41371bec-026d-4870-be67-625f9b2551ca", mix.RecordingId);
        Assert.Equal(2002, mix.Year);
        Assert.Contains(
            "arid:0383dadf-2a4e-4d10-a46a-e9e041da8eb3",
            RecordingMatcher.EarlierQuery(mix)
        );

        var original = RecordingMatcher.Original(
            mix,
            Fixture("recording-search-bohemian-rhapsody-earlier.json")
        );

        Assert.Equal("41371bec-026d-4870-be67-625f9b2551ca", original.RecordingId);
        Assert.Equal(1975, original.Year);
        Assert.Equal(OriginalRelease, original.Release!.Id);
    }

    [Fact]
    public void A_live_take_keeps_its_own_year_and_looks_for_nothing_earlier()
    {
        var live = RecordingMatcher.Pick(
            Fixture("recording-search-bohemian-rhapsody.json"),
            TimeSpan.FromSeconds(338.2)
        )!;

        Assert.Equal(2004, live.Year);
        Assert.Null(RecordingMatcher.EarlierQuery(live));
        Assert.Same(
            live,
            RecordingMatcher.Original(
                live,
                Fixture("recording-search-bohemian-rhapsody-earlier.json")
            )
        );
    }

    [Fact]
    public void A_remix_titled_as_one_is_not_dated_by_the_song_it_remixes()
    {
        var remix = RecordingMatcher.Pick(
            Search(
                """
                { "id": "remix", "score": 100, "length": 200000, "title": "Song (Club Remix)",
                  "first-release-date": "2010", "artist-credit": [ { "artist": { "id": "a" } } ] }
                """
            ),
            TimeSpan.FromSeconds(200)
        )!;

        Assert.Equal(2010, RecordingMatcher.Original(remix, EarlierSong()).Year);
    }

    [Fact]
    public void A_remaster_titled_as_one_is_dated_by_the_song_and_another_artists_song_is_not()
    {
        var remaster = RecordingMatcher.Pick(
            Search(
                """
                { "id": "remaster", "score": 100, "length": 200000, "title": "Song (2011 Remaster)",
                  "first-release-date": "2011", "artist-credit": [ { "artist": { "id": "a" } } ] }
                """
            ),
            TimeSpan.FromSeconds(200)
        )!;

        Assert.StartsWith("recording:\"Song\" AND arid:a", RecordingMatcher.EarlierQuery(remaster));

        var original = RecordingMatcher.Original(remaster, EarlierSong());

        Assert.Equal(1999, original.Year);
        Assert.Equal("song-album", original.Release!.Id);
    }

    [Fact]
    public void A_release_with_an_empty_date_is_not_taken_for_the_earliest()
    {
        var search = Search(
            """
            {
              "id": "r", "score": 100, "length": 200000, "first-release-date": "1975",
              "releases": [
                { "id": "undated", "status": "Official", "date": "",
                  "release-group": { "primary-type": "Album" } },
                { "id": "dated", "status": "Official", "date": "1975",
                  "release-group": { "primary-type": "Album" } }
              ]
            }
            """
        );

        Assert.Equal(
            "dated",
            RecordingMatcher.Pick(search, TimeSpan.FromSeconds(200))!.Release!.Id
        );
    }

    private const string OriginalRelease = "c7b58f24-5758-41a2-a918-8fd793785b91";

    /// <summary>The song by artist a on an album in 1999, by artist b in 1990, and live by a in 1995.</summary>
    private static JsonElement EarlierSong() =>
        Search(
            """
            { "id": "song", "title": "Song", "first-release-date": "1999-03-01",
              "artist-credit": [ { "artist": { "id": "a" } } ],
              "releases": [ { "id": "song-album", "status": "Official", "date": "1999-03-01",
                              "release-group": { "primary-type": "Album" } } ] },
            { "id": "other", "title": "Song", "first-release-date": "1990",
              "artist-credit": [ { "artist": { "id": "b" } } ],
              "releases": [ { "id": "other-album", "status": "Official", "date": "1990",
                              "release-group": { "primary-type": "Album" } } ] },
            { "id": "live", "title": "Song", "first-release-date": "1995", "disambiguation": "live",
              "artist-credit": [ { "artist": { "id": "a" } } ],
              "releases": [ { "id": "live-album", "status": "Official", "date": "1995",
                              "release-group": { "primary-type": "Album" } } ] }
            """
        );

    [Fact]
    public void A_recording_with_no_official_release_has_a_year_and_no_release()
    {
        var match = RecordingMatcher.Pick(AroundTheWorld(), TimeSpan.FromSeconds(205.5))!;

        Assert.Equal(2006, match.Year);
        Assert.Null(match.Release);
    }
}
