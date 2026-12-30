using System.Net;
using System.Net.Http.Json;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Api;

public sealed class PageApiTests : IAsyncLifetime
{
    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync() => _crateside = await SyntheticCrateside.StartAsync();

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    [Fact]
    public async Task A_page_is_marked_seen_under_who_asked()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "seen",
            new { requestedBy = "maintainer", url = SyntheticCrateside.TheoryTab }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var action = Assert.Single(_crateside.Actions.For(SyntheticCrateside.Judged));

        Assert.Equal(UserActionKind.PageSeen, action.Kind);
        Assert.Equal("maintainer", action.By);
    }

    [Fact]
    public async Task A_related_recording_is_confirmed_and_taken_back()
    {
        var body = new
        {
            requestedBy = "maintainer",
            url = SyntheticCrateside.TheoryTab,
            relation = "speed-up",
            shift = 3,
        };

        using var confirmed = await SendAsync(HttpMethod.Put, "related", body);

        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(new PageRelation(RecordingRelation.SpeedUp, 3, true), Related());

        using var cleared = await SendAsync(HttpMethod.Delete, "related", body);

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null(Related());
    }

    [Fact]
    public async Task A_proposed_page_is_said_to_be_the_tracks_own_and_taken_back()
    {
        var body = new { requestedBy = "maintainer", url = SyntheticCrateside.TheoryTab };

        using var unproposed = await SendAsync(HttpMethod.Put, "own", body);

        Assert.Equal(HttpStatusCode.Conflict, unproposed.StatusCode);

        _crateside.Ledger.Record(
            new RunRecord
            {
                RecordedAt = new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.Zero),
                Song = "Proposed",
                SourceUrl = $"https://music.youtube.com/watch?v={SyntheticCrateside.Judged}",
                Confidence = KeyConfidence.High,
                Center = new("C", DiatonicMode.Ionian),
                Sources =
                [
                    new RunSource
                    {
                        Url = SyntheticCrateside.TheoryTab,
                        Kind = SourceKind.Authoritative,
                        StatesKey = "C major",
                        Relation = RecordingRelation.Sample,
                    },
                ],
            }
        );

        using var said = await SendAsync(HttpMethod.Put, "own", body);
        var answer = await said.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, said.StatusCode);
        Assert.Contains("\"summary\"", answer);
        Assert.Null(Related());
        Assert.Equal(
            UserActionKind.PageOwnRecording,
            Assert.Single(_crateside.Actions.For(SyntheticCrateside.Judged)).Kind
        );

        using var cleared = await SendAsync(HttpMethod.Delete, "related", body);

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(new PageRelation(RecordingRelation.Sample, 0, false), Related());
    }

    [Fact]
    public async Task The_page_changed_filter_is_accepted()
    {
        using var response = await _crateside.Client.GetAsync(
            "/api/tracks?filter=PageChanged",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_request_that_names_nobody_an_uncited_page_or_a_wide_shift_is_refused()
    {
        using var nobody = await SendAsync(
            HttpMethod.Post,
            "seen",
            new { requestedBy = " ", url = SyntheticCrateside.TheoryTab }
        );
        // Only Track details may name no one; a body cannot say it is Track details.
        using var posing = await SendAsync(
            HttpMethod.Post,
            "seen",
            new { fromThePage = true, url = SyntheticCrateside.TheoryTab }
        );
        Assert.Equal(HttpStatusCode.BadRequest, posing.StatusCode);
        using var uncited = await SendAsync(
            HttpMethod.Post,
            "seen",
            new
            {
                requestedBy = "maintainer",
                url = "https://www.hooktheory.com/theorytab/view/a/b",
            }
        );
        using var wide = await SendAsync(
            HttpMethod.Put,
            "related",
            new
            {
                requestedBy = "maintainer",
                url = SyntheticCrateside.TheoryTab,
                relation = "sample",
                shift = 12,
            }
        );

        Assert.Equal(HttpStatusCode.BadRequest, nobody.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, uncited.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wide.StatusCode);
        Assert.Empty(_crateside.Actions.For(SyntheticCrateside.Judged));
    }

    private PageRelation? Related()
    {
        Assert.True(
            _crateside
                .Ledger.Read()
                .TryGetLatestByTrackKey(SyntheticCrateside.Judged, out var verdict)
        );

        return verdict
            .Basis!.Pages.Single(page => page.Url == SyntheticCrateside.TheoryTab)
            .Related;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string page, object body)
    {
        using var request = new HttpRequestMessage(
            method,
            $"/api/tracks/{SyntheticCrateside.Judged}/pages/{page}"
        )
        {
            Content = JsonContent.Create(body),
        };

        return await _crateside.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
