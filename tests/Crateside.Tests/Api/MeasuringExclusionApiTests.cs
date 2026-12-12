using System.Net;
using System.Net.Http.Json;
using Crateside.Core.Marks;
using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Api;

public sealed class MeasuringExclusionApiTests : IAsyncLifetime
{
    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync() => _crateside = await SyntheticCrateside.StartAsync();

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    [Fact]
    public async Task A_stretch_in_seconds_is_marked_under_who_asked_and_shown_in_the_listing()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            SyntheticCrateside.Judged,
            new
            {
                requestedBy = "agent: coordination",
                startSeconds = 230.0,
                endSeconds = 277.0,
                reason = "Fade-out, then an answering-machine message",
            }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var held = _crateside.Exclusions.Of(SyntheticCrateside.Song)!;
        var added = Assert.Single(held.Stretches, each => each.StartSeconds == 230);

        Assert.Equal(277, added.EndSeconds);
        Assert.Equal("3:50–4:37", added.Typed);
        Assert.Equal("Fade-out, then an answering-machine message", added.Reason);

        var action = Assert.Single(_crateside.Actions.For(SyntheticCrateside.Judged));

        Assert.Equal(UserActionKind.MarkSet, action.Kind);
        Assert.Equal("Not fit for measuring", action.Detail);
        Assert.Equal("agent: coordination", action.By);

        var listed = await _crateside.Client.GetFromJsonAsync<MeasuringExclusionsView>(
            "/api/measuring-exclusions",
            TestContext.Current.CancellationToken
        );

        Assert.Contains(
            Assert.Single(listed!.Tracks).Stretches,
            each => each.StartSeconds == 230 && each.EndSeconds == 277
        );
    }

    [Fact]
    public async Task A_stretch_typed_as_the_strip_takes_it_is_read_against_the_warp()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            SyntheticCrateside.Judged,
            new
            {
                requestedBy = "agent: coordination",
                range = "2–3",
                reason = "Crowd noise",
            }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            _crateside.Exclusions.Of(SyntheticCrateside.Song)!.Stretches,
            each => each.Typed == "2–3" && each.Reason == "Crowd noise"
        );
    }

    [Fact]
    public async Task A_stretch_is_lifted_by_its_typed_range_or_its_seconds_and_a_stretch_not_marked_is_a_404()
    {
        using var typed = await SendAsync(
            HttpMethod.Delete,
            SyntheticCrateside.Judged,
            new { requestedBy = "maintainer", range = "3–4" }
        );

        Assert.Equal(HttpStatusCode.OK, typed.StatusCode);
        Assert.Null(_crateside.Exclusions.Of(SyntheticCrateside.Song));

        _crateside.Exclusions.AddStretch(
            SyntheticCrateside.Song,
            new MeasuringStretch
            {
                StartSeconds = 10,
                EndSeconds = 20,
                Typed = "0:10–0:20",
                Reason = "Noise",
            }
        );

        using var missing = await SendAsync(
            HttpMethod.Delete,
            SyntheticCrateside.Judged,
            new
            {
                requestedBy = "maintainer",
                startSeconds = 50.0,
                endSeconds = 60.0,
            }
        );
        using var seconds = await SendAsync(
            HttpMethod.Delete,
            SyntheticCrateside.Judged,
            new
            {
                requestedBy = "maintainer",
                startSeconds = 10.2,
                endSeconds = 19.9,
            }
        );

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, seconds.StatusCode);
        Assert.Null(_crateside.Exclusions.Of(SyntheticCrateside.Song));
    }

    [Fact]
    public async Task Marking_the_whole_track_replaces_the_stretches_and_deleting_with_no_stretch_clears_it()
    {
        using var marked = await SendAsync(
            HttpMethod.Post,
            SyntheticCrateside.Judged,
            new
            {
                requestedBy = "agent: coordination",
                wholeTrack = true,
                reason = "A live recording with no steady tempo",
            }
        );

        Assert.Equal(HttpStatusCode.OK, marked.StatusCode);
        Assert.True(_crateside.Exclusions.Of(SyntheticCrateside.Song)!.WholeTrack);
        Assert.Empty(_crateside.Exclusions.Of(SyntheticCrateside.Song)!.Stretches);

        using var cleared = await SendAsync(
            HttpMethod.Delete,
            SyntheticCrateside.Judged,
            new { requestedBy = "maintainer" }
        );

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null(_crateside.Exclusions.Of(SyntheticCrateside.Song));
    }

    [Fact]
    public async Task A_request_with_no_asker_no_reason_or_no_stretch_is_a_400_and_changes_nothing()
    {
        var before = _crateside.Exclusions.Of(SyntheticCrateside.Song);
        object[] bodies =
        [
            new
            {
                requestedBy = " ",
                wholeTrack = true,
                reason = "x",
            },
            new
            {
                requestedBy = "agent: coordination",
                startSeconds = 1.0,
                endSeconds = 9.0,
                reason = " ",
            },
            new { requestedBy = "agent: coordination", reason = "x" },
            new
            {
                requestedBy = "agent: coordination",
                startSeconds = 9.0,
                endSeconds = 1.0,
                reason = "x",
            },
            new
            {
                requestedBy = "agent: coordination",
                range = "nonsense",
                reason = "x",
            },
        ];

        foreach (var body in bodies)
        {
            using var response = await SendAsync(HttpMethod.Post, SyntheticCrateside.Judged, body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(before, _crateside.Exclusions.Of(SyntheticCrateside.Song));
        Assert.Empty(_crateside.Actions.All());
    }

    [Fact]
    public async Task An_unknown_track_is_a_404()
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "NoSuchTrack1",
            new
            {
                requestedBy = "maintainer",
                wholeTrack = true,
                reason = "x",
            }
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string trackKey, object body) =>
        _crateside.Client.SendAsync(
            new HttpRequestMessage(method, $"/api/tracks/{trackKey}/measuring-exclusions")
            {
                Content = JsonContent.Create(body),
            },
            TestContext.Current.CancellationToken
        );
}
