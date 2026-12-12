using Crateside.Core.Library;
using Crateside.Core.Tracks;

namespace Crateside.Tests.Tracks;

/// <summary>What Tools' Working on search lists (#262).</summary>
public sealed class TrackPickerTests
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

    private static readonly Func<TrackRow, bool> HueyOnly = TrackPicker.Pickable([
        new LibrarySong { Song = Huey.Song, Name = Huey.Title },
    ]);

    private static string[] Titles(string search) =>
        [.. TrackPicker.Find(Rows, search, _ => true).Hits.Select(hit => hit.Row.Title)];

    [Theory]
    [InlineData("love crazy")]
    [InlineData("jay z crazy")]
    public void Words_out_of_order_find_the_track(string search) =>
        Assert.Equal([CrazyInLove.Title], Titles(search));

    [Theory]
    [InlineData("pop lock drop it")]
    [InlineData("POP, LOCK & DROP IT!")]
    public void Punctuation_and_case_are_ignored(string search) =>
        Assert.Equal([Huey.Title], Titles(search));

    [Fact]
    public void An_accent_is_ignored() =>
        Assert.Equal([Mandalorian.Title], Titles("goransson mandalorian"));

    [Fact]
    public void A_video_ID_finds_the_track() => Assert.Equal([Huey.Title], Titles("zOmccz4mCBQ"));

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=zOmccz4mCBQ")]
    [InlineData("https://youtu.be/zOmccz4mCBQ?si=abc")]
    [InlineData("https://music.youtube.com/watch?v=zOmccz4mCBQ&list=x")]
    public void A_pasted_YouTube_link_finds_the_track(string link) =>
        Assert.Equal([Huey.Title], Titles(link));

    [Fact]
    public void A_misspelling_gives_near_matches_flagged_as_such()
    {
        var found = TrackPicker.Find(Rows, "beyonse crazy in lov", _ => true);

        Assert.True(found.NearMatches);
        Assert.Equal([CrazyInLove], [.. found.Hits.Select(hit => hit.Row)]);
    }

    [Fact]
    public void An_exact_search_is_not_flagged_as_near() =>
        Assert.False(TrackPicker.Find(Rows, "crazy", _ => true).NearMatches);

    [Fact]
    public void Nonsense_finds_nothing()
    {
        var found = TrackPicker.Find(Rows, "xqzv", _ => true);

        Assert.Empty(found.Hits);
        Assert.True(found.NearMatches);
    }

    [Fact]
    public void A_hit_the_tool_cannot_use_is_returned_as_not_pickable()
    {
        var found = TrackPicker.Find(Rows, "crazy love", HueyOnly);
        var hit = Assert.Single(found.Hits);

        Assert.Same(CrazyInLove, hit.Row);
        Assert.False(hit.Pickable);
        Assert.True(Assert.Single(TrackPicker.Find(Rows, "huey", HueyOnly).Hits).Pickable);
    }

    [Fact]
    public void At_most_eight_rows_are_listed()
    {
        TrackRow[] many =
        [
            .. Enumerable
                .Range(0, 20)
                .Select(index => new TrackRow
                {
                    TrackKey = $"track{index:00}xxxx",
                    Title = $"Artist - Song {index}",
                }),
        ];

        Assert.Equal(TrackPicker.Shown, TrackPicker.Find(many, "song", _ => true).Hits.Count);
        Assert.Equal(8, TrackPicker.Shown);
    }

    [Fact]
    public void A_song_is_matched_to_its_row_by_song_identity_ignoring_case()
    {
        var pickable = TrackPicker.Pickable([
            new LibrarySong { Song = Mandalorian.Song.ToUpperInvariant(), Name = "x" },
        ]);

        Assert.True(pickable(Mandalorian));
        Assert.False(pickable(Huey));
    }
}
