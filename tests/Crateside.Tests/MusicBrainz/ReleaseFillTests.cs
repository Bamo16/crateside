using System.Net;
using System.Text;
using Crateside.Core;
using Crateside.Core.Imports;
using Crateside.Core.Ledger;
using Crateside.Core.MusicBrainz;

namespace Crateside.Tests.MusicBrainz;

public sealed class ReleaseFillTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Sources(
        string label,
        HttpStatusCode cover = HttpStatusCode.OK,
        bool reachable = true,
        int busy = 0
    ) : HttpMessageHandler
    {
        private int _busy = busy;

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var url = request.RequestUri!.ToString();

            Asked.Add(url);

            if (!reachable)
                throw new HttpRequestException("offline");

            if (url.Contains("musicbrainz.org") && _busy-- > 0)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            return Task.FromResult(
                url switch
                {
                    _ when url.Contains("/ws/2/recording?") => Json(
                        File.ReadAllText(
                            Path.Combine(
                                AppContext.BaseDirectory,
                                "Fixtures",
                                "MusicBrainz",
                                "recording-search-around-the-world.json"
                            )
                        )
                    ),
                    _ when url.Contains("/ws/2/release/") => Json(
                        $$"""{ "label-info": [ { "label": { "name": "{{label}}" } } ] }"""
                    ),
                    _ when url.Contains("coverartarchive.org") => new HttpResponseMessage(cover)
                    {
                        Content = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xD9]),
                    },
                    _ => new HttpResponseMessage(HttpStatusCode.NotFound),
                }
            );
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
    }

    private ReleaseLookup Lookup(Sources sources) =>
        new(
            new FixedHttpClientFactory(new HttpClient(sources)),
            new MusicBrainzGate(TimeProvider.System, TimeSpan.Zero, TimeSpan.Zero),
            new CratesidePaths { CoversFolder = Path.Combine(_root, "covers") }
        );

    private static ReleaseFill Fill(int? year = null, string? label = null) =>
        new("key", ReleaseFillOutcome.Filled, At, 1, Year: year, Label: label);

    [Fact]
    public void A_track_with_no_source_release_shows_the_fills_year_and_label_marked_as_filled()
    {
        var line = ReleaseLine.Describe(null, Fill(1999, "Virgin"));

        Assert.Equal(["1999 (from MusicBrainz)", "label Virgin (from MusicBrainz)"], line);
    }

    [Fact]
    public void A_year_from_an_upload_is_replaced_by_the_fills_release_year()
    {
        var upload = new Release { Year = 2019, YearKind = YearKind.Upload };

        var line = ReleaseLine.Describe(upload, Fill(1999));

        Assert.Equal(["1999 (from MusicBrainz)"], line);
    }

    [Fact]
    public void An_upload_year_stays_when_the_fill_has_no_year()
    {
        var upload = new Release { Year = 2019, YearKind = YearKind.Upload };

        Assert.Equal(
            ["uploaded 2019"],
            ReleaseLine.Describe(upload, Fill(label: "Virgin")).Take(1)
        );
    }

    [Fact]
    public void A_release_year_and_a_label_tag_in_the_file_win_over_the_fill()
    {
        var tagged = new Release
        {
            Album = "Homework",
            Year = 1997,
            YearKind = YearKind.Release,
            Organization = "Soma",
        };

        var line = ReleaseLine.Describe(tagged, Fill(1999, "Virgin"));

        Assert.Equal(["Homework", "1997", "label Soma"], line);
    }

    [Fact]
    public void An_empty_label_and_no_year_in_the_file_are_filled_while_its_album_stays()
    {
        var tagged = new Release { Album = "Homework", Organization = "" };

        var line = ReleaseLine.Describe(tagged, Fill(1999, "Virgin"));

        Assert.Equal(
            ["Homework", "1999 (from MusicBrainz)", "label Virgin (from MusicBrainz)"],
            line
        );
    }

    [Fact]
    public void A_file_with_a_year_but_no_label_takes_only_the_label_from_the_fill()
    {
        var tagged = new Release { Year = 1997, YearKind = YearKind.Release };

        var line = ReleaseLine.Describe(tagged, Fill(1999, "Virgin"));

        Assert.Equal(["1997", "label Virgin (from MusicBrainz)"], line);
    }

    [Fact]
    public async Task A_match_gives_the_year_the_labelled_release_and_a_saved_cover()
    {
        var lookup = Lookup(new Sources("Virgin"));

        var fill = await lookup.AskAsync(
            "abc123",
            "Daft Punk",
            "Around the World",
            TimeSpan.FromSeconds(240),
            At,
            Ct
        );

        Assert.Equal(ReleaseFillOutcome.Filled, fill.Outcome);
        Assert.Equal(1999, fill.Year);
        Assert.Equal("Virgin", fill.Label);
        Assert.Equal("Album", fill.ReleaseType);
        Assert.True(File.Exists(Path.Combine(_root, "covers", fill.CoverFile!)));
    }

    [Fact]
    public async Task No_label_is_none()
    {
        var fill = await Lookup(new Sources("[no label]"))
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(240), At, Ct);

        Assert.Null(fill.Label);
        Assert.Equal(1999, fill.Year);
    }

    [Fact]
    public async Task A_release_with_no_cover_art_is_still_filled_without_a_cover()
    {
        var fill = await Lookup(new Sources("Virgin", HttpStatusCode.NotFound))
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(240), At, Ct);

        Assert.Equal(ReleaseFillOutcome.Filled, fill.Outcome);
        Assert.Null(fill.CoverFile);
    }

    [Fact]
    public async Task A_track_of_another_length_matches_nothing_and_asks_nothing_more()
    {
        var sources = new Sources("Virgin");

        var fill = await Lookup(sources)
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(122), At, Ct);

        Assert.Equal(ReleaseFillOutcome.NoMatch, fill.Outcome);
        Assert.Single(sources.Asked);
    }

    [Fact]
    public async Task A_busy_musicbrainz_is_asked_again_and_the_track_is_filled()
    {
        var sources = new Sources("Virgin", busy: 3);

        var fill = await Lookup(sources)
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(240), At, Ct);

        Assert.Equal(ReleaseFillOutcome.Filled, fill.Outcome);
        Assert.Equal("Virgin", fill.Label);
        Assert.Equal(4, sources.Asked.TakeWhile(url => url == sources.Asked[0]).Count());
    }

    [Fact]
    public async Task Musicbrainz_busy_through_every_retry_is_no_answer()
    {
        var sources = new Sources("Virgin", busy: int.MaxValue);

        var fill = await Lookup(sources)
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(240), At, Ct);

        Assert.Equal(ReleaseFillOutcome.NoAnswer, fill.Outcome);
        Assert.Equal(MusicBrainzGate.Attempts, sources.Asked.Count);
    }

    [Fact]
    public async Task An_unreachable_source_is_no_answer_which_is_asked_again()
    {
        var fill = await Lookup(new Sources("Virgin", reachable: false))
            .AskAsync("abc123", "Daft Punk", "Around the World", TimeSpan.FromSeconds(240), At, Ct);

        Assert.Equal(ReleaseFillOutcome.NoAnswer, fill.Outcome);
        Assert.False(fill.IsSettled);
    }

    [Fact]
    public void A_fill_is_kept_across_stores_counts_its_tries_and_is_forgotten_on_a_swap()
    {
        var store = new ReleaseFillStore(_ledger);

        store.Record(Fill(1999, "Virgin") with { Attempts = 0, RecordingId = "rec" });
        store.Record(new ReleaseFill("key", ReleaseFillOutcome.NoAnswer, At, 0));

        var reread = new ReleaseFillStore(_ledger).Read()["key"];

        Assert.Equal(2, reread.Attempts);
        Assert.Equal(ReleaseFillOutcome.NoAnswer, reread.Outcome);

        store.Forget("key");

        Assert.Empty(new ReleaseFillStore(_ledger).Read());
    }

    [Fact]
    public void Three_unanswered_tries_settle_a_track_and_a_no_match_settles_at_once()
    {
        var unanswered = new ReleaseFill("key", ReleaseFillOutcome.NoAnswer, At, 2);

        Assert.False(unanswered.IsSettled);
        Assert.True((unanswered with { Attempts = 3 }).IsSettled);
        Assert.True(new ReleaseFill("key", ReleaseFillOutcome.NoMatch, At, 1).IsSettled);
    }
}
