using System.Net;
using System.Text;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Http;

namespace Crateside.Tests.Playlist;

/// <summary>YouTube's answer to a channel request, and the count of requests made.</summary>
internal sealed class FakeYouTube : HttpClientFactory
{
    public const string Channel = "Synthetic Channel";

    private int _requests;

    public int Requests => Volatile.Read(ref _requests);

    /// <summary>How many of the next requests fail.</summary>
    public int Failures { get; set; }

    /// <summary>Completed when a request may be answered.</summary>
    public Task Released { get; set; } = Task.CompletedTask;

    /// <summary>A stored consent whose access token needs no refresh.</summary>
    public static TokenResponse Token() =>
        new()
        {
            AccessToken = "access",
            RefreshToken = "refresh",
            ExpiresInSeconds = 3600,
            IssuedUtc = DateTime.UtcNow,
        };

    protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) =>
        new Handler(this);

    private sealed class Handler(FakeYouTube youTube) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Interlocked.Increment(ref youTube._requests);
            await youTube.Released.WaitAsync(cancellationToken);

            if (youTube.Failures > 0)
            {
                youTube.Failures--;

                return new(HttpStatusCode.Forbidden) { Content = new StringContent("{}") };
            }

            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$$"""{"items":[{"snippet":{"title":"{{{Channel}}}"}}]}""",
                    Encoding.UTF8,
                    "application/json"
                ),
            };
        }
    }
}
