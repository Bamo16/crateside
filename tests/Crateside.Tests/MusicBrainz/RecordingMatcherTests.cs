using System.Text.Json;
using Crateside.Core.MusicBrainz;

namespace Crateside.Tests.MusicBrainz;

public sealed class RecordingMatcherTests
{
    private static JsonElement AroundTheWorld() =>
        JsonElement.Parse(
            File.ReadAllText(
                Path.Combine(
                    AppContext.BaseDirectory,
                    "Fixtures",
                    "MusicBrainz",
                    "recording-search-around-the-world.json"
                )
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
    public void A_recording_with_no_official_release_has_a_year_and_no_release()
    {
        var match = RecordingMatcher.Pick(AroundTheWorld(), TimeSpan.FromSeconds(205.5))!;

        Assert.Equal(2006, match.Year);
        Assert.Null(match.Release);
    }
}
