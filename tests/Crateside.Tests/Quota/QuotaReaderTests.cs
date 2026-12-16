using System.Globalization;
using System.Net;
using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Quota;

namespace Crateside.Tests.Quota;

/// <summary>Reading an undocumented meter: every failure has to end as unknown, not a throw.</summary>
public sealed class QuotaReaderTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    public QuotaReaderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    private string CredentialsWith(string token)
    {
        var path = Path.Combine(_root, ".credentials.json");

        File.WriteAllText(
            path,
            JsonSerializer.Serialize(new { claudeAiOauth = new { accessToken = token } })
        );

        return path;
    }

    // A real response from 2026-09-03, trimmed. limits carries a different number for the same
    // window (23 against 22.0), so it is a fallback and not a synonym.
    private const string RealisticPayload = """
        {
          "five_hour": {
            "utilization": 22.0,
            "resets_at": "2026-09-03T19:49:59.789047-05:00",
            "limit_dollars": null, "used_dollars": null, "locked_reason": null
          },
          "seven_day": { "utilization": 25.0, "resets_at": "2026-09-09T04:00:00-05:00" },
          "limits": [
            { "kind": "session", "group": "session", "percent": 23, "is_active": false },
            { "kind": "weekly_all", "group": "weekly", "percent": 25, "is_active": true }
          ],
          "member_dashboard_available": true,
          "tangelo": null, "iguana_necktie": null, "juniper_tide": null
        }
        """;

    [Fact]
    public async Task Reads_the_five_hour_window_out_of_a_realistic_payload()
    {
        var reader = Reader(HttpStatusCode.OK, RealisticPayload, out _);

        var quota = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.True(quota.IsKnown);

        Assert.Equal(22.0, quota.Utilization);
        Assert.Equal(
            DateTimeOffset.Parse("2026-09-03T19:49:59.789047-05:00", CultureInfo.InvariantCulture),
            quota.ResetsAt
        );
        Assert.Equal(4, quota.ResetsAt!.Value.ToUniversalTime().Day);
    }

    [Fact]
    public void Reads_the_weekly_window_beside_the_five_hour_one()
    {
        var quota = QuotaReader.Parse(RealisticPayload);

        Assert.Equal(25.0, quota.WeeklyUtilization);
        Assert.Equal(
            DateTimeOffset.Parse("2026-09-09T04:00:00-05:00", CultureInfo.InvariantCulture),
            quota.WeeklyResetsAt
        );
    }

    [Fact]
    public void A_null_five_hour_window_reads_as_unknown_while_the_week_still_reads()
    {
        var quota = QuotaReader.Parse(
            """
            {
              "five_hour": null,
              "seven_day": { "utilization": 82.0, "resets_at": "2026-11-13T23:00:00-06:00" }
            }
            """
        );

        Assert.False(quota.IsKnown);
        Assert.Equal(82.0, quota.WeeklyUtilization);
    }

    [Fact]
    public void Falls_back_to_the_weekly_row_of_limits_when_seven_day_is_missing()
    {
        var quota = QuotaReader.Parse(
            """{ "five_hour": { "utilization": 5.0 }, "limits": [{ "kind": "weekly_all", "percent": 88 }] }"""
        );

        Assert.Equal(88, quota.WeeklyUtilization);
        Assert.Equal(5.0, quota.Utilization);
    }

    [Fact]
    public void Falls_back_to_the_session_row_of_limits_when_utilization_is_renamed()
    {
        // The kind tag keeps the weekly window, in the same array, from being read as this one.
        var quota = QuotaReader.Parse(
            """
            {
              "five_hour": { "percent": 22.0 },
              "limits": [
                { "kind": "weekly_all", "percent": 25 },
                { "kind": "session", "percent": 23, "resets_at": "2026-09-03T19:49:59-05:00" }
              ]
            }
            """
        );

        Assert.Equal(23, quota.Utilization);
        Assert.NotNull(quota.ResetsAt);
    }

    [Fact]
    public async Task Sends_the_token_and_the_beta_opt_in()
    {
        var reader = Reader(HttpStatusCode.OK, RealisticPayload, out var handler);

        await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Bearer", handler.Sent?.Headers.Authorization?.Scheme);
        Assert.Equal("token-value", handler.Sent?.Headers.Authorization?.Parameter);
        Assert.Contains("oauth-2025-04-20", handler.Sent?.Headers.GetValues("anthropic-beta")!);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, RealisticPayload)]
    [InlineData(HttpStatusCode.InternalServerError, RealisticPayload)]
    [InlineData(HttpStatusCode.OK, "not json at all")]
    [InlineData(HttpStatusCode.OK, """{"five_hour":{}}""")]
    [InlineData(HttpStatusCode.OK, """{"five_hour":{"percent":43}}""")]
    [InlineData(HttpStatusCode.OK, """{"limits":[{"percent":43}]}""")]
    public async Task Anything_it_cannot_read_is_unknown_rather_than_an_error(
        HttpStatusCode status,
        string payload
    )
    {
        // The last two carry the renamed field with no kind tag to recover it from.
        var quota = await Reader(status, payload, out _)
            .ReadAsync(TestContext.Current.CancellationToken);

        Assert.False(quota.IsKnown);
        Assert.Null(quota.Utilization);
    }

    [Fact]
    public async Task No_credentials_file_means_unknown_and_no_request()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, RealisticPayload);

        var reader = new QuotaReader(
            new FixedHttpClientFactory(
                new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") }
            ),
            new CratesidePaths()
        )
        {
            CredentialsPath = Path.Combine(_root, "nothing-here.json"),
            StatePath = Path.Combine(_root, "usage-state.json"),
        };

        Assert.False((await reader.ReadAsync(TestContext.Current.CancellationToken)).IsKnown);
        Assert.Null(handler.Sent);
    }

    private QuotaReader ReaderOver(
        HttpMessageHandler handler,
        string credentials,
        TimeProvider? clock = null,
        Microsoft.Extensions.Logging.ILogger? log = null
    ) =>
        new(
            new FixedHttpClientFactory(
                new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") }
            ),
            new CratesidePaths()
        )
        {
            CredentialsPath = credentials,
            StatePath = Path.Combine(_root, "usage-state.json"),
            Clock = clock ?? TimeProvider.System,
            Log = log,
        };

    [Fact]
    public async Task A_401_reads_the_credentials_again_and_retries_once_with_the_renewed_token()
    {
        var path = CredentialsWith("old-token");
        var handler = new SequenceHandler(request =>
        {
            if (request.Headers.Authorization!.Parameter == "old-token")
            {
                CredentialsWith("new-token");

                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(RealisticPayload),
            };
        });

        var quota = await ReaderOver(handler, path)
            .ReadAsync(TestContext.Current.CancellationToken);

        Assert.True(quota.IsKnown);
        Assert.Equal(["old-token", "new-token"], handler.Tokens);
    }

    [Fact]
    public async Task A_401_with_an_unchanged_file_is_not_retried()
    {
        var handler = new SequenceHandler(_ => new HttpResponseMessage(
            HttpStatusCode.Unauthorized
        ));

        var quota = await ReaderOver(handler, CredentialsWith("same-token"))
            .ReadAsync(TestContext.Current.CancellationToken);

        Assert.False(quota.IsKnown);
        Assert.Equal("usage http 401", quota.Error);
        Assert.Single(handler.Tokens);
    }

    [Fact]
    public async Task An_expired_token_on_disk_sends_no_request_and_is_logged_once()
    {
        var path = Path.Combine(_root, ".credentials.json");
        var clock = new MovableClock(
            DateTimeOffset.Parse("2026-12-14T06:00:00Z", CultureInfo.InvariantCulture)
        );

        File.WriteAllText(
            path,
            JsonSerializer.Serialize(
                new
                {
                    claudeAiOauth = new
                    {
                        accessToken = "stale-token",
                        expiresAt = clock.GetUtcNow().AddMinutes(-5).ToUnixTimeMilliseconds(),
                    },
                }
            )
        );

        var handler = new SequenceHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var log = new CountingLogger();
        var reader = ReaderOver(handler, path, clock, log);

        var first = await reader.ReadAsync(TestContext.Current.CancellationToken);

        clock.Advance(QuotaReader.BackOff + TimeSpan.FromMinutes(1));

        var second = await reader.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Empty(handler.Tokens);
        Assert.True(first.Refused);
        Assert.True(second.Refused);
        Assert.Equal("token expired", second.Error);
        Assert.Equal(1, log.Warnings);
    }

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public void Advance(TimeSpan by) => now += by;

        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingLogger : Microsoft.Extensions.Logging.ILogger
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            if (logLevel == Microsoft.Extensions.Logging.LogLevel.Warning)
                Warnings++;
        }
    }

    private sealed class SequenceHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        public List<string?> Tokens { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Tokens.Add(request.Headers.Authorization?.Parameter);

            return Task.FromResult(respond(request));
        }
    }

    private QuotaReader Reader(HttpStatusCode status, string payload, out CapturingHandler handler)
    {
        handler = new CapturingHandler(status, payload);

        return new QuotaReader(
            new FixedHttpClientFactory(
                new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") }
            ),
            new CratesidePaths()
        )
        {
            CredentialsPath = CredentialsWith("token-value"),
            StatePath = Path.Combine(_root, "usage-state.json"),
        };
    }

    private sealed class CapturingHandler(HttpStatusCode status, string payload)
        : HttpMessageHandler
    {
        public HttpRequestMessage? Sent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Sent = request;

            return Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(payload) }
            );
        }
    }
}
