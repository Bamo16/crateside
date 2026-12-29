using System.Net;
using System.Text.Json;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Verdict;

/// <summary>Checks of real TheoryTabs, trimmed from what Hooktheory served on 2026-12-28.</summary>
public sealed class PageChecksTests : IDisposable
{
    private const string Lollipop = "https://www.hooktheory.com/theorytab/view/lil-wayne/lollipop";
    private const string ReadyToGo =
        "https://www.hooktheory.com/theorytab/view/republica/ready-to-go";

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );
    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero)
    );
    private readonly Site _site = new();
    private readonly LedgerStore _ledger;
    private readonly PageChecks _checks;
    private int _readingsMarked;

    public PageChecksTests()
    {
        _ledger = new LedgerStore(Path.Combine(_folder, "ledger.db"), _clock);
        _checks = new PageChecks(
            _ledger,
            new SourcePages(new FixedHttpClientFactory(new HttpClient(_site)), _clock),
            _clock,
            () => _readingsMarked++
        );
    }

    [Fact]
    public async Task A_first_check_reads_the_whole_page_and_a_later_one_only_asks_the_date()
    {
        var ct = TestContext.Current.CancellationToken;

        var first = await _checks.CheckAsync([Lollipop], ct);

        Assert.Equal(new PageCheckOutcome.Finished(1, 1), first);
        Assert.Equal(5, _site.Asked);
        Assert.Equal(1, _readingsMarked);

        _clock.Advance(TimeSpan.FromDays(31));
        _site.Asked = 0;

        var again = await _checks.CheckAsync([Lollipop], ct);

        Assert.Equal(new PageCheckOutcome.Finished(1, 0), again);
        Assert.Equal(1, _site.Asked);

        var reading = Assert.Single(_ledger.CheckedReadings()).Value;

        Assert.Equal("fender", reading.Tab?.LastEditor);
        Assert.Equal(
            DateTimeOffset.FromUnixTimeMilliseconds(1793734108169),
            reading.Tab?.LastEdited
        );
        Assert.Contains(reading.Keys, key => key is { Section: "Chorus", Key: "D dorian" });
    }

    [Fact]
    public async Task A_refusal_stops_the_pass_and_keeps_nothing_partly_read()
    {
        _site.RefuseScores = true;

        var outcome = await _checks.CheckAsync(
            [Lollipop, ReadyToGo],
            TestContext.Current.CancellationToken
        );

        Assert.IsType<PageCheckOutcome.Stopped>(outcome);
        Assert.Equal(2, _site.Asked);
        Assert.Empty(_ledger.CheckedReadings());
        Assert.Empty(_ledger.PageChecksByUrl());
    }

    [Fact]
    public async Task A_counted_page_is_due_until_checked_and_again_after_thirty_days()
    {
        _ledger.Record(Cites(ReadyToGo));

        Assert.Equal([ReadyToGo], _checks.Due());

        await _checks.CheckAsync(_checks.Due(), TestContext.Current.CancellationToken);

        Assert.Empty(_checks.Due());

        _clock.Advance(TimeSpan.FromDays(31));

        Assert.Equal([ReadyToGo], _checks.Due());
    }

    private RunRecord Cites(string url) =>
        new()
        {
            RecordedAt = _clock.GetUtcNow(),
            Song = "a - b",
            SourceUrl = "https://music.youtube.com/watch?v=NSLYAT7sjAA",
            Confidence = KeyConfidence.High,
            Center = new("D", DiatonicMode.Aeolian),
            Lookups = JsonSerializer.Serialize(
                new[]
                {
                    new
                    {
                        site = "Hooktheory",
                        status = "Found",
                        pages = new[]
                        {
                            new
                            {
                                site = "Hooktheory",
                                url,
                                keys = new[] { new { key = "D minor", section = "Chorus" } },
                            },
                        },
                    },
                }
            ),
        };

    public void Dispose()
    {
        _checks.Dispose();
        _ledger.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Serves the trimmed pages, and a score with no key for any section.</summary>
    private sealed class Site : HttpMessageHandler
    {
        public int Asked { get; set; }

        public bool RefuseScores { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Asked++;
            var url = request.RequestUri!;

            if (url.Host is "api.hooktheory.com")
                return Answer(
                    RefuseScores ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK,
                    "{}"
                );

            var song = url.Segments[^1];

            return Answer(
                HttpStatusCode.OK,
                File.ReadAllText(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        "Fixtures",
                        "SourcePages",
                        $"hooktheory-{song}.html"
                    )
                )
            );
        }

        private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
