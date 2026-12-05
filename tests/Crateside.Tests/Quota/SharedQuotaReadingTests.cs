using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crateside.Core;
using Crateside.Core.Quota;
using Microsoft.Extensions.Logging;

namespace Crateside.Tests.Quota;

/// <summary>
/// The usage endpoint answers for everyone at once, so crateside and the Claude Code hooks share one
/// cached reading in a state file (#252). A temp path stands in for the real one.
/// </summary>
public sealed class SharedQuotaReadingTests : IDisposable
{
    private const string Payload = """
        {
          "five_hour": { "utilization": 22.5, "resets_at": "2026-12-05T19:00:00+00:00" },
          "seven_day": { "utilization": 75.0, "resets_at": "2026-12-09T08:59:59+00:00" },
          "seven_day_breakdown": { "window_started_at": "2026-12-02T08:59:59+00:00" },
          "limits": [
            { "kind": "session", "percent": 23, "resets_at": "2026-12-05T19:00:00+00:00" },
            { "kind": "weekly_all", "percent": 75, "resets_at": "2026-12-09T08:59:59+00:00" },
            { "kind": "weekly_scoped", "percent": 4, "resets_at": "2026-12-09T08:59:59+00:00",
              "scope": { "model": { "display_name": "Opus" } } }
          ]
        }
        """;

    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeClock _clock = new(Start);

    public SharedQuotaReadingTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    private string StatePath => Path.Combine(_root, "usage", "state.json");

    private QuotaReader Reader(CountingHandler handler)
    {
        var credentials = Path.Combine(_root, ".credentials.json");
        File.WriteAllText(
            credentials,
            JsonSerializer.Serialize(new { claudeAiOauth = new { accessToken = "token-value" } })
        );

        return new QuotaReader(
            new FixedHttpClientFactory(
                new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") }
            ),
            new CratesidePaths()
        )
        {
            CredentialsPath = credentials,
            StatePath = StatePath,
            Clock = _clock,
        };
    }

    [Fact]
    public async Task Concurrent_reads_share_one_request()
    {
        var handler = new CountingHandler(HttpStatusCode.OK, Payload) { Delay = 200 };
        var reader = Reader(handler);
        var ct = TestContext.Current.CancellationToken;

        var readings = await Task.WhenAll(
            Enumerable.Range(0, 12).Select(_ => reader.ReadAsync(ct))
        );

        Assert.Equal(1, handler.Requests);
        Assert.All(readings, r => Assert.Equal(22.5, r.Utilization));
    }

    [Fact]
    public async Task A_fresh_state_file_means_no_request()
    {
        var handler = new CountingHandler(HttpStatusCode.OK, Payload);
        var ct = TestContext.Current.CancellationToken;

        await Reader(handler).ReadAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(1.9));
        var again = await Reader(handler).ReadAsync(ct);

        Assert.Equal(1, handler.Requests);
        Assert.Equal(75.0, again.WeeklyUtilization);
    }

    [Fact]
    public async Task A_state_file_the_hook_wrote_is_used_without_a_request()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(
            StatePath,
            $$"""
            {
              "fetched_at": "{{Start.AddMinutes(-1):yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}",
              "session": { "kind": "session", "percent": 0, "resets_at": null, "percent_precise": 0 },
              "weekly": { "kind": "weekly_all", "percent": 75, "resets_at": "2026-12-09T08:59:59.760316+00:00", "percent_precise": 74.6 },
              "week_started_at": "2026-12-02T08:59:59.760316+00:00",
              "scoped": []
            }
            """
        );
        var handler = new CountingHandler(HttpStatusCode.OK, Payload);

        var quota = await Reader(handler).ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, handler.Requests);
        Assert.Equal(0, quota.Utilization);
        Assert.Equal(74.6, quota.WeeklyUtilization);
        Assert.Equal(Start.AddMinutes(-1), quota.ReadAt);
    }

    [Fact]
    public async Task A_stale_file_is_fetched_again_once()
    {
        var handler = new CountingHandler(HttpStatusCode.OK, Payload);
        var ct = TestContext.Current.CancellationToken;

        await Reader(handler).ReadAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(2.1));
        await Reader(handler).ReadAsync(ct);

        Assert.Equal(2, handler.Requests);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[1, 2, 3]")]
    [InlineData("""{ "weekly": "high", "session": 7, "fetched_at": 12 }""")]
    [InlineData("""{ "fetched_at": "2026-12-05T12:00:00.000Z" }""")]
    public async Task A_file_it_cannot_use_is_ignored_and_replaced_by_a_fetch(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath, content);
        var handler = new CountingHandler(HttpStatusCode.OK, Payload);

        var quota = await Reader(handler).ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.Requests);
        Assert.Equal(75.0, quota.WeeklyUtilization);
        Assert.Equal(
            75,
            JsonNode.Parse(File.ReadAllText(StatePath))!["weekly"]!["percent"]!.GetValue<int>()
        );
    }

    [Fact]
    public async Task A_missing_folder_is_created_by_the_fetch()
    {
        Assert.False(Directory.Exists(Path.GetDirectoryName(StatePath)));

        await Reader(new CountingHandler(HttpStatusCode.OK, Payload))
            .ReadAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(StatePath));
    }

    [Fact]
    public async Task A_429_means_no_further_request_for_five_minutes_and_the_last_values_stay()
    {
        var ct = TestContext.Current.CancellationToken;
        await Reader(new CountingHandler(HttpStatusCode.OK, Payload)).ReadAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(6));

        var refused = new CountingHandler(HttpStatusCode.TooManyRequests, "{}");
        var first = await Reader(refused).ReadAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(4.9));
        var second = await Reader(refused).ReadAsync(ct);
        var forced = await Reader(refused).RefreshAsync(ct);

        Assert.Equal(1, refused.Requests);
        Assert.NotNull(first.FailedAt);
        Assert.Equal(75.0, second.WeeklyUtilization);
        Assert.Equal("usage http 429", second.Error);
        Assert.Equal("usage http 429", forced.Error);

        _clock.Advance(TimeSpan.FromMinutes(0.2));
        await Reader(refused).ReadAsync(ct);

        Assert.Equal(2, refused.Requests);
    }

    [Fact]
    public async Task A_refused_first_read_is_unknown_and_still_backs_off()
    {
        var refused = new CountingHandler(HttpStatusCode.TooManyRequests, "{}");
        var ct = TestContext.Current.CancellationToken;

        var quota = await Reader(refused).ReadAsync(ct);
        await Reader(refused).ReadAsync(ct);

        Assert.False(quota.IsKnown);
        Assert.Equal(1, refused.Requests);
    }

    [Fact]
    public async Task Refresh_forces_a_fetch_but_not_more_than_once_a_minute()
    {
        var handler = new CountingHandler(HttpStatusCode.OK, Payload);
        var reader = Reader(handler);
        var ct = TestContext.Current.CancellationToken;

        await reader.ReadAsync(ct);
        await reader.RefreshAsync(ct);
        Assert.Equal(1, handler.Requests);

        _clock.Advance(TimeSpan.FromSeconds(61));
        await reader.RefreshAsync(ct);
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task The_file_it_writes_keeps_the_hooks_shape()
    {
        await Reader(new CountingHandler(HttpStatusCode.OK, Payload))
            .ReadAsync(TestContext.Current.CancellationToken);

        var file = JsonNode.Parse(File.ReadAllText(StatePath))!.AsObject();

        Assert.NotNull(file["fetched_at"]?.GetValue<string>());
        Assert.Equal("session", file["session"]!["kind"]!.GetValue<string>());
        Assert.Equal(23, file["session"]!["percent"]!.GetValue<int>());
        Assert.Equal(22.5, file["session"]!["percent_precise"]!.GetValue<double>());
        Assert.Equal("weekly_all", file["weekly"]!["kind"]!.GetValue<string>());
        Assert.Equal(75, file["weekly"]!["percent"]!.GetValue<int>());
        Assert.NotNull(file["weekly"]!["resets_at"]?.GetValue<string>());
        Assert.NotNull(file["week_started_at"]?.GetValue<string>());
        Assert.Equal("Opus", file["scoped"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(4, file["scoped"]![0]!["percent"]!.GetValue<int>());
        Assert.Null(file["error"]);
        Assert.Null(file["failed_at"]);
    }

    [Fact]
    public async Task A_refusal_adds_error_and_failed_at_and_keeps_the_rest_of_the_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await Reader(new CountingHandler(HttpStatusCode.OK, Payload)).ReadAsync(ct);
        _clock.Advance(TimeSpan.FromMinutes(6));

        await Reader(new CountingHandler(HttpStatusCode.TooManyRequests, "{}")).ReadAsync(ct);
        var file = JsonNode.Parse(File.ReadAllText(StatePath))!.AsObject();

        Assert.Equal("usage http 429", file["error"]!.GetValue<string>());
        Assert.NotNull(file["failed_at"]);
        Assert.Equal(75, file["weekly"]!["percent"]!.GetValue<int>());
        Assert.Equal(
            Start.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"),
            file["fetched_at"]!.GetValue<string>()
        );
    }

    [Fact]
    public async Task A_fetch_logs_one_line()
    {
        var log = new ListLogger();
        var reader = Reader(new CountingHandler(HttpStatusCode.OK, Payload));
        reader.Log = log;
        var ct = TestContext.Current.CancellationToken;

        await reader.ReadAsync(ct);
        await reader.ReadAsync(ct);

        Assert.Single(log.Lines);
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Add(formatter(state, exception));
    }

    private sealed class CountingHandler(HttpStatusCode status, string payload) : HttpMessageHandler
    {
        private int _requests;

        public int Delay { get; init; }

        public int Requests => _requests;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Interlocked.Increment(ref _requests);

            if (Delay > 0)
                await Task.Delay(Delay, ct);

            return new HttpResponseMessage(status) { Content = new StringContent(payload) };
        }
    }
}
