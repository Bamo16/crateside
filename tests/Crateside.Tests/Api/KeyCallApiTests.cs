using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Api;

public sealed class KeyCallApiTests : IAsyncLifetime
{
    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync() => _crateside = await SyntheticCrateside.StartAsync();

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    [Fact]
    public async Task A_not_sure_call_is_recorded_under_who_asked_and_shows_on_the_track()
    {
        _crateside.Time.Advance(TimeSpan.FromHours(1));

        var call = await PostAsync(
            new
            {
                requestedBy = "agent: test",
                key = "C minor",
                sure = false,
            }
        );

        Assert.Equal("C minor", (string?)call["key"]);
        Assert.False((bool?)call["sure"]);
        Assert.Equal("Low", (string?)call["confidence"]);

        var latest = Latest();

        Assert.True(latest.NotSure);
        Assert.Equal(DecidedBy.Person, latest.DecidedBy);

        var action = Assert.Single(_crateside.Actions.For(SyntheticCrateside.Judged));

        Assert.Equal(UserActionKind.KeyChosen, action.Kind);
        Assert.Equal("agent: test", action.By);
        Assert.Equal("C minor, not sure", action.Detail);

        var track = await ReadTrackAsync();

        Assert.True((bool?)track["row"]!["verdict"]!["notSure"]);
        Assert.Equal("your call, not sure", (string?)track["row"]!["basisWord"]);
    }

    [Fact]
    public async Task Sureness_changes_on_the_same_key_and_records_a_new_run()
    {
        _crateside.Time.Advance(TimeSpan.FromHours(1));
        await PostAsync(new { requestedBy = "agent: test", key = "C minor" });
        _crateside.Time.Advance(TimeSpan.FromHours(1));

        using var doubted = await SurenessAsync(new { requestedBy = "agent: test", sure = false });

        Assert.Equal(HttpStatusCode.OK, doubted.StatusCode);
        Assert.True(Latest().NotSure);
        Assert.Equal("C minor", Latest().Key);

        using var again = await SurenessAsync(new { requestedBy = "agent: test", sure = false });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task A_call_of_the_users_keeps_the_judges_run_beside_it_for_the_whys()
    {
        Assert.Null(_crateside.Details.Find(SyntheticCrateside.Judged).Evidence!.JudgeRun);
        _crateside.Time.Advance(TimeSpan.FromHours(1));
        await PostAsync(
            new
            {
                requestedBy = "agent: test",
                key = "C minor",
                sure = false,
            }
        );

        var evidence = _crateside.Details.Find(SyntheticCrateside.Judged).Evidence!;

        Assert.Equal(DecidedBy.Person, evidence.DecidedBy);
        Assert.Equal(DecidedBy.Judge, evidence.JudgeRun!.DecidedBy);
    }

    [Fact]
    public async Task A_track_with_no_call_of_the_users_has_no_sureness_to_change()
    {
        using var response = await SurenessAsync(new { requestedBy = "agent: test", sure = false });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(_crateside.Actions.All());
    }

    [Fact]
    public async Task A_request_that_names_nobody_or_no_key_is_refused_and_records_nothing()
    {
        foreach (
            var body in new object[]
            {
                new { key = "C minor" },
                new { requestedBy = "x" },
                new { requestedBy = "x", key = "H major" },
                new
                {
                    requestedBy = "x",
                    key = "C minor",
                    mode = "Aeolian",
                },
            }
        )
        {
            using var response = await SendAsync(HttpMethod.Post, "key", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Empty(_crateside.Actions.All());
        Assert.Equal(DecidedBy.Judge, Latest().DecidedBy);
    }

    private LedgerRun Latest()
    {
        Assert.True(
            _crateside
                .Ledger.Read()
                .TryGetLatestByTrackKey(SyntheticCrateside.Judged, out var latest)
        );

        return latest!;
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body) =>
        _crateside.Client.SendAsync(
            new HttpRequestMessage(method, $"/api/tracks/{SyntheticCrateside.Judged}/{path}")
            {
                Content = JsonContent.Create(body),
            },
            TestContext.Current.CancellationToken
        );

    private Task<HttpResponseMessage> SurenessAsync(object body) =>
        SendAsync(HttpMethod.Put, "key/sureness", body);

    private async Task<JsonNode> PostAsync(object body)
    {
        using var response = await SendAsync(HttpMethod.Post, "key", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ParseAsync(response);
    }

    private async Task<JsonNode> ReadTrackAsync()
    {
        using var response = await _crateside.Client.GetAsync(
            $"/api/tracks/{SyntheticCrateside.Judged}",
            TestContext.Current.CancellationToken
        );

        return await ParseAsync(response);
    }

    private static async Task<JsonNode> ParseAsync(HttpResponseMessage response) =>
        JsonNode.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
        )!;
}
