using Crateside.Core.Tracks;

namespace Crateside.Tests.Tracks;

/// <summary>The header's search box: which song a name, an ID or a link opens, and what it offers otherwise (#263).</summary>
public sealed class HeaderLookupTests
{
    private static readonly TrackRow CrazyInLove = new()
    {
        TrackKey = "T6xbOPSUe8M",
        Title = "Beyoncé, JAŸ-Z - Crazy In Love",
    };

    private static readonly TrackRow Huey = new()
    {
        TrackKey = "zOmccz4mCBQ",
        Title = "Huey - Pop, Lock & Drop It",
    };

    private static readonly TrackRow Mandalorian = new()
    {
        TrackKey = "name:Ludwig Göransson - The Mandalorian",
        Title = "Ludwig Göransson - The Mandalorian",
    };

    private static readonly TrackRow[] Rows = [CrazyInLove, Huey, Mandalorian];

    private static string? Opened(string query) =>
        HeaderLookup.Find(Rows, query).Hits.FirstOrDefault() is { } hit
            ? HeaderLookup.SongHref(hit.Row)
            : null;

    [Fact]
    public void A_name_opens_the_song_page() =>
        Assert.Equal("song/T6xbOPSUe8M", Opened("love crazy"));

    [Fact]
    public void A_video_id_opens_the_song_page() =>
        Assert.Equal("song/zOmccz4mCBQ", Opened("zOmccz4mCBQ"));

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=zOmccz4mCBQ")]
    [InlineData("https://music.youtube.com/watch?v=zOmccz4mCBQ&list=RDAMVM")]
    [InlineData("https://youtu.be/zOmccz4mCBQ?si=abc")]
    public void A_pasted_link_opens_the_song_page(string link) =>
        Assert.Equal("song/zOmccz4mCBQ", Opened(link));

    [Fact]
    public void A_name_only_track_opens_by_its_key() =>
        Assert.Equal(
            "song/name%3ALudwig%20G%C3%B6ransson%20-%20The%20Mandalorian",
            Opened("mandalorian")
        );

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/playlist?list=PLabc123")]
    [InlineData("https://example.com/some/track")]
    public void A_link_crateside_lacks_offers_adding_it_and_lists_nothing(string link)
    {
        var found = HeaderLookup.Find(Rows, link);

        Assert.Empty(found.Hits);
        Assert.Equal(link, found.NotInCrateside);
        Assert.Equal($"tracks?add={Uri.EscapeDataString(link)}", HeaderLookup.AddHref(link));
    }

    [Fact]
    public void Words_that_match_nothing_are_not_a_link()
    {
        var found = HeaderLookup.Find(Rows, "Californian");

        Assert.Null(found.NotInCrateside);
        Assert.Empty(found.Hits);
    }

    [Fact]
    public void More_than_eight_matches_offer_all_of_them_on_tracks()
    {
        TrackRow[] many =
        [
            .. Enumerable
                .Range(1, 23)
                .Select(number => new TrackRow
                {
                    TrackKey = $"name:Song {number}",
                    Title = $"Artist - Song {number}",
                }),
        ];

        var found = HeaderLookup.Find(many, "Artist song");

        Assert.Equal(8, found.Hits.Count);
        Assert.Equal(23, found.Total);
        Assert.True(found.HasMore);
        Assert.Equal("tracks?q=Artist%20song", HeaderLookup.AllMatchesHref(" Artist song "));
    }

    [Fact]
    public void Eight_matches_or_fewer_offer_nothing_more()
    {
        var found = HeaderLookup.Find(Rows, "love");

        Assert.False(found.HasMore);
    }
}
