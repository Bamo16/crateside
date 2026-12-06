using System.Net;
using Crateside.Core.Playlist;
using Crateside.Core.WorkLists;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Playlist;

/// <summary>Removing entries from the Queue playlist, against a YouTube that answers as told.</summary>
public sealed class PlaylistRemoverTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeYouTube _youtube = new();
    private readonly ProtectedTokenStore _tokens;
    private readonly PlaylistRemover _remover;

    public PlaylistRemoverTests()
    {
        Directory.CreateDirectory(_directory);

        _tokens = new ProtectedTokenStore(
            DataProtectionProvider.Create("crateside-tests"),
            Path.Combine(_directory, "tokens")
        );
        _remover = new PlaylistRemover(
            new PlaylistAuthorizer(
                Options.Create(
                    new PlaylistOptions { ClientId = "client", ClientSecret = "secret" }
                ),
                _tokens,
                new PlaylistWriteAccess(TimeProvider.System)
            ),
            new Through(_youtube)
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private Task Authorized() =>
        _tokens.StoreAsync(
            "crateside",
            new TokenResponse
            {
                AccessToken = "access",
                RefreshToken = "refresh",
                ExpiresInSeconds = 3600,
                IssuedUtc = DateTime.UtcNow,
            }
        );

    private static WorkItem Item(string? playlistItemId, string title = "Artist - Song") =>
        new()
        {
            PlaylistItemId = playlistItemId,
            TrackKey = "2E33rkabbF4",
            Title = title,
        };

    private Task<IReadOnlyList<RemovalResult>> RemoveAsync(params WorkItem[] items) =>
        _remover.RemoveAsync(items, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Nothing_to_remove_asks_nothing_of_youtube_even_unauthorized()
    {
        Assert.Empty(await RemoveAsync());
        Assert.Empty(_youtube.Deleted);
    }

    [Fact]
    public async Task Removing_without_access_says_to_grant_it()
    {
        var refused = await Assert.ThrowsAsync<PlaylistUnavailableException>(() =>
            RemoveAsync(Item("PLI-1"))
        );

        Assert.Contains("Grant access", refused.Message);
        Assert.Empty(_youtube.Deleted);
    }

    [Fact]
    public async Task An_entry_youtube_deletes_is_removed()
    {
        await Authorized();

        var result = Assert.Single(await RemoveAsync(Item("PLI-1")));

        Assert.True(result.Removed);
        Assert.Equal("PLI-1", result.PlaylistItemId);
        Assert.Equal(["PLI-1"], _youtube.Deleted);
    }

    [Fact]
    public async Task An_entry_already_gone_counts_as_removed_so_a_retry_is_safe()
    {
        await Authorized();
        _youtube.Answers["PLI-1"] = Error(HttpStatusCode.NotFound, "playlistItemNotFound");

        Assert.True(Assert.Single(await RemoveAsync(Item("PLI-1"))).Removed);
    }

    [Fact]
    public async Task A_track_the_playlist_no_longer_holds_is_not_sent_to_youtube()
    {
        await Authorized();

        var result = Assert.Single(await RemoveAsync(Item(null)));

        Assert.False(result.Removed);
        Assert.Equal("It is not in the playlist.", result.Reason);
        Assert.Empty(_youtube.Deleted);
    }

    [Fact]
    public async Task An_account_that_cannot_modify_the_playlist_is_named_and_not_worth_retrying()
    {
        await Authorized();
        _youtube.Answers["PLI-1"] = Error(HttpStatusCode.Forbidden, "forbidden");

        var result = Assert.Single(await RemoveAsync(Item("PLI-1")));

        Assert.False(result.Removed);
        Assert.StartsWith(
            "forbidden: the authorized account cannot modify this playlist",
            result.Reason
        );
        Assert.False(result.CanSucceedLater);
    }

    [Fact]
    public async Task Spent_quota_is_explained_and_worth_retrying()
    {
        await Authorized();
        _youtube.Answers["PLI-1"] = Error(HttpStatusCode.Forbidden, "quotaExceeded");

        var result = Assert.Single(await RemoveAsync(Item("PLI-1")));

        Assert.Contains("Each delete costs 50 units", result.Reason);
        Assert.True(result.CanSucceedLater);
    }

    [Fact]
    public async Task A_youtube_that_times_out_is_worth_retrying()
    {
        await Authorized();
        _youtube.TimesOut = "PLI-1";

        var result = Assert.Single(await RemoveAsync(Item("PLI-1")));

        Assert.False(result.Removed);
        Assert.StartsWith("YouTube could not be reached", result.Reason);
        Assert.True(result.CanSucceedLater);
    }

    [Fact]
    public async Task One_entry_failing_does_not_stop_the_rest_and_each_keeps_its_place()
    {
        await Authorized();
        _youtube.Answers["PLI-2"] = Error(HttpStatusCode.InternalServerError, "backendError");

        var results = await RemoveAsync(
            Item("PLI-1", "One"),
            Item("PLI-2", "Two"),
            Item("PLI-3", "Three")
        );

        Assert.Equal(["One", "Two", "Three"], results.Select(result => result.Title));
        Assert.Equal([true, false, true], results.Select(result => result.Removed));
        Assert.True(results[1].CanSucceedLater);
        Assert.Equal(["PLI-1", "PLI-2", "PLI-3"], _youtube.Deleted);
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string reason) =>
        new(status)
        {
            Content = new StringContent(
                $$$"""{"error":{"code":{{{(int)status}}},"message":"{{{reason}}}","errors":[{"reason":"{{{reason}}}","message":"{{{reason}}}"}]}}""",
                System.Text.Encoding.UTF8,
                "application/json"
            ),
        };

    /// <summary>The Data API's playlistItems.delete: 204 unless told otherwise for an entry.</summary>
    private sealed class FakeYouTube : HttpMessageHandler
    {
        public Dictionary<string, HttpResponseMessage> Answers { get; } = [];

        public List<string> Deleted { get; } = [];

        public string? TimesOut { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Assert.Equal(HttpMethod.Delete, request.Method);

            var id = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["id"]!;

            Deleted.Add(id);

            if (id == TimesOut)
                throw new TaskCanceledException("The request timed out.");

            return Task.FromResult(
                Answers.Remove(id, out var answer)
                    ? answer
                    : new HttpResponseMessage(HttpStatusCode.NoContent)
            );
        }
    }

    private sealed class Through(HttpMessageHandler handler) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => handler;
    }
}
