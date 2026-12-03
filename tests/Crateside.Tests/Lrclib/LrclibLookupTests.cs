using System.Net;
using System.Text;
using Crateside.Core.Lrclib;

namespace Crateside.Tests.Lrclib;

public sealed class LrclibLookupTests
{
    private sealed class Lrclib(Func<string, (HttpStatusCode Status, string Body)> answer)
        : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.ToString());

            Asked.Add(url);

            var (status, body) = answer(url);

            return Task.FromResult(
                new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                }
            );
        }
    }

    private static (HttpStatusCode, string) Missing => (HttpStatusCode.NotFound, "{}");

    private static Task<LrclibAnswer> AskAsync(
        Lrclib lrclib,
        string artist = "deadmau5",
        string title = "Strobe",
        double duration = 632
    ) =>
        new LrclibLookup(
            new FixedHttpClientFactory(new HttpClient(lrclib)),
            TimeSpan.Zero
        ).AskAsync(artist, title, duration, TestContext.Current.CancellationToken);

    private static string Hit(string artist, double duration, bool instrumental) =>
        $$"""{ "artistName": "{{artist}}", "trackName": "Strobe", "duration": {{duration}}, "instrumental": {{(
            instrumental ? "true" : "false"
        )}} }""";

    [Fact]
    public async Task An_exact_entry_marked_instrumental_decides_alone()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get")
                ? (HttpStatusCode.OK, Hit("deadmau5", 632, instrumental: true))
                : throw new InvalidOperationException("search was not needed")
        );

        Assert.Equal(LrclibAnswer.Instrumental, await AskAsync(lrclib));
        Assert.Contains("duration=632", lrclib.Asked.Single());
    }

    [Fact]
    public async Task An_exact_entry_with_lyrics_is_a_vocal_track()
    {
        var lrclib = new Lrclib(_ => (HttpStatusCode.OK, Hit("Daft Punk", 430, false)));

        Assert.Equal(
            LrclibAnswer.HasLyrics,
            await AskAsync(lrclib, "Daft Punk", "Around the World", 429)
        );
    }

    [Fact]
    public async Task A_miss_then_a_search_whose_counted_hits_all_agree_is_instrumental()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get")
                ? Missing
                : (
                    HttpStatusCode.OK,
                    $"[{Hit("deadmau5", 631.98, true)}, {Hit("Deadmau5", 634, true)}]"
                )
        );

        Assert.Equal(LrclibAnswer.Instrumental, await AskAsync(lrclib));
        Assert.Equal(2, lrclib.Asked.Count);
    }

    [Fact]
    public async Task One_dissenting_counted_hit_makes_it_a_vocal_track()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get")
                ? Missing
                : (
                    HttpStatusCode.OK,
                    $"[{Hit("deadmau5", 632, true)}, {Hit("deadmau5", 633, false)}]"
                )
        );

        Assert.Equal(LrclibAnswer.HasLyrics, await AskAsync(lrclib));
    }

    [Fact]
    public async Task A_hit_far_off_the_duration_or_by_another_artist_is_not_counted()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get")
                ? Missing
                : (
                    HttpStatusCode.OK,
                    $"[{Hit("deadmau5", 652, false)}, {Hit("Somebody Else", 632, false)}, {Hit("deadmau5", 630, true)}]"
                )
        );

        Assert.Equal(LrclibAnswer.Instrumental, await AskAsync(lrclib));
    }

    [Fact]
    public async Task A_search_with_nothing_counted_is_not_found()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get")
                ? Missing
                : (HttpStatusCode.OK, $"[{Hit("deadmau5", 242, true)}]")
        );

        Assert.Equal(LrclibAnswer.NotFound, await AskAsync(lrclib));
    }

    [Fact]
    public async Task The_search_asks_by_the_first_credited_artist_and_the_title_without_its_edition()
    {
        var lrclib = new Lrclib(url =>
            url.Contains("/api/get") ? Missing : (HttpStatusCode.OK, "[]")
        );

        await AskAsync(lrclib, "deadmau5 feat. Kaskade", "I Remember (Extended Mix)");

        var search = lrclib.Asked.Single(url => url.Contains("/api/search"));

        Assert.Contains("artist_name=deadmau5&", search);
        Assert.EndsWith("track_name=I Remember", search);
    }

    [Theory]
    [InlineData("Strobe (Radio Edit)", "Strobe")]
    [InlineData("Strobe (Original Mix)", "Strobe")]
    [InlineData("Strobe (Extended Version)", "Strobe")]
    [InlineData("Heroes (2017 Remaster)", "Heroes")]
    [InlineData("Strobe (Kaskade Remix)", "Strobe (Kaskade Remix)")]
    [InlineData("Caramelldansen (Speedy Mixes)", "Caramelldansen (Speedy Mixes)")]
    public void An_editions_tail_is_dropped_and_a_remix_bracket_kept(string title, string asked) =>
        Assert.Equal(asked, LrclibLookup.WithoutVersionTail(title));

    [Fact]
    public async Task A_source_that_cannot_be_reached_is_no_answer()
    {
        var lrclib = new Lrclib(_ => (HttpStatusCode.ServiceUnavailable, string.Empty));

        Assert.Equal(LrclibAnswer.NoAnswer, await AskAsync(lrclib));
    }
}
