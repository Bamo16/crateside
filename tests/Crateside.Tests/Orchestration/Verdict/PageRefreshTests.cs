using System.Net;
using Crateside.Core.Orchestration.Verdict;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Verdict;

public sealed class PageRefreshTests : IDisposable
{
    private const string Cited = "https://www.hooktheory.com/theorytab/view/kendrick-lamar/humble";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeTimeProvider _time = new(
        DateTimeOffset.Parse("2026-12-03T12:00:00+00:00")
    );

    private readonly ScriptedPages _pages = new();

    private string OutPath => Path.Combine(_directory, "page-refresh.jsonl");

    public PageRefreshTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private PageRefresh Refresh(HostSpacing? spacing = null) =>
        new(_pages, spacing ?? new HostSpacing(_time, TimeSpan.Zero), _time);

    /// <summary>A target titled by its track key, so the scripted pages can tell targets apart.</summary>
    private static PageRefreshTarget Target(string trackKey, params string[] pages) =>
        new(trackKey, "Kendrick Lamar", trackKey) { Pages = pages };

    private IReadOnlyList<string> KeptTracks() =>
        [.. File.ReadLines(OutPath).Select(line => line.Split('"')[3])];

    [Fact]
    public async Task Each_track_is_kept_as_a_line_and_a_second_run_skips_it()
    {
        await Refresh()
            .RunAsync([Target("a"), Target("b")], OutPath, TestContext.Current.CancellationToken);
        var again = await Refresh()
            .RunAsync(
                [Target("a"), Target("b"), Target("c")],
                OutPath,
                TestContext.Current.CancellationToken
            );

        Assert.Equal(["a", "b", "c"], KeptTracks());
        Assert.Equal(new PageRefreshOutcome.Finished(1), again);
        Assert.Equal(3, _pages.Lookups);
    }

    [Fact]
    public async Task A_site_it_cannot_reach_stops_the_run_without_keeping_that_track()
    {
        _pages.Unreachable.Add("b");

        var outcome = await Refresh()
            .RunAsync(
                [Target("a"), Target("b"), Target("c")],
                OutPath,
                TestContext.Current.CancellationToken
            );

        Assert.Equal(["a"], KeptTracks());
        Assert.Equal(new PageRefreshOutcome.Stopped(1, "b", "Hooktheory: rate limited"), outcome);
    }

    [Fact]
    public async Task A_cited_page_the_lookup_did_not_find_is_fetched_by_its_address()
    {
        await Refresh()
            .RunAsync([Target("a", Cited)], OutPath, TestContext.Current.CancellationToken);

        var line = File.ReadAllText(OutPath);
        Assert.Equal([Cited], _pages.Fetched);
        Assert.Contains("\"cited\":[{", line);
        Assert.Contains("\"contributors\":[\"one\",\"two\",\"three\"]", line);
    }

    [Fact]
    public async Task A_refusal_the_spacing_saw_stops_the_run()
    {
        var spacing = new HostSpacing(_time, TimeSpan.Zero)
        {
            InnerHandler = new Answering(HttpStatusCode.TooManyRequests),
        };
        using var invoker = new HttpMessageInvoker(spacing);
        using var request = new HttpRequestMessage(HttpMethod.Get, Cited);
        using var response = await invoker.SendAsync(
            request,
            TestContext.Current.CancellationToken
        );

        var outcome = await Refresh(spacing)
            .RunAsync([Target("a")], OutPath, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(OutPath));
        Assert.Equal(
            new PageRefreshOutcome.Stopped(
                0,
                "a",
                "www.hooktheory.com answered 429 Too Many Requests"
            ),
            outcome
        );
    }

    [Fact]
    public async Task Requests_to_one_host_wait_out_the_gap()
    {
        var spacing = new HostSpacing(_time, TimeSpan.FromSeconds(1))
        {
            InnerHandler = new Answering(HttpStatusCode.OK),
        };
        using var invoker = new HttpMessageInvoker(spacing);
        using var first = new HttpRequestMessage(HttpMethod.Get, Cited);
        using var second = new HttpRequestMessage(HttpMethod.Get, Cited);
        using var other = new HttpRequestMessage(HttpMethod.Get, "https://www.musicnotes.com/");

        var a = invoker.SendAsync(first, CancellationToken.None);
        var b = invoker.SendAsync(second, CancellationToken.None);
        var c = invoker.SendAsync(other, CancellationToken.None);
        await Task.WhenAll(a, c);

        Assert.False(b.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(1));
        (await b).Dispose();
        (await a).Dispose();
        (await c).Dispose();
    }

    private sealed class ScriptedPages : ISourcePages
    {
        public HashSet<string> Unreachable { get; } = [];

        public List<string> Fetched { get; } = [];

        public int Lookups { get; private set; }

        public Task<IReadOnlyList<SiteLookup>> FetchAsync(
            string artist,
            string title,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<SiteLookup>> FetchAsync(
            string artist,
            string title,
            IReadOnlyList<string> alsoCredited,
            string? album,
            CancellationToken ct = default
        )
        {
            Lookups++;

            return Task.FromResult<IReadOnlyList<SiteLookup>>(
                Unreachable.Contains(title)
                    ? [new("Hooktheory", LookupStatus.Unreachable, []) { Error = "rate limited" }]
                    : [new("Hooktheory", LookupStatus.NotFound, [])]
            );
        }

        public Task<PageFetch> FetchPageAsync(string address, CancellationToken ct = default)
        {
            Fetched.Add(address);

            return Task.FromResult<PageFetch>(
                new PageFetch.Found(
                    new FetchedPage
                    {
                        Site = "Hooktheory",
                        Url = address,
                        Keys = [new("C# minor", "Verse", 75)],
                        Tab = new HooktheoryTab { Contributors = ["one", "two", "three"] },
                    }
                )
            );
        }
    }

    private sealed class Answering(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(status));
    }
}
