using Crateside.Core.WorkLists;
using Google;
using Google.Apis.Services;
using Google.Apis.YouTube.v3;

namespace Crateside.Core.Playlist;

/// <summary>
/// Deletes items from the Queue playlist, at 50 quota units each against the default 10,000 a day.
/// </summary>
public sealed class PlaylistRemover(PlaylistAuthorizer authorizer)
{
    private readonly Google.Apis.Http.IHttpClientFactory? _http;

    /// <summary>Sends YouTube's requests through <paramref name="http"/>, for tests.</summary>
    internal PlaylistRemover(
        PlaylistAuthorizer authorizer,
        Google.Apis.Http.IHttpClientFactory http
    )
        : this(authorizer) => _http = http;

    /// <summary>
    /// Removes the given items independently, with a per-item account; one already gone reports
    /// as removed, so a retry is safe.
    /// </summary>
    public async Task<IReadOnlyList<RemovalResult>> RemoveAsync(
        IReadOnlyList<WorkItem> items,
        CancellationToken ct = default
    )
    {
        if (items.Count == 0)
            return [];

        if (await authorizer.GetCredentialAsync(ct) is not { } credential)
            throw new PlaylistUnavailableException(
                "Not authorized to modify the playlist. Grant access and try again."
            );

        using var service = new YouTubeService(
            new BaseClientService.Initializer
            {
                ApplicationName = "crateside",
                HttpClientInitializer = credential,
                HttpClientFactory = _http,
            }
        );

        var results = new List<RemovalResult>(items.Count);

        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();

            results.Add(await RemoveOneAsync(service, item, ct));
        }

        return results;
    }

    private static async Task<RemovalResult> RemoveOneAsync(
        YouTubeService service,
        WorkItem item,
        CancellationToken ct
    )
    {
        // A track crateside is working that the playlist no longer holds has nothing to remove.
        if (item.PlaylistItemId is not { Length: > 0 } id)
            return new RemovalResult
            {
                PlaylistItemId = string.Empty,
                Title = item.Title,
                Removed = false,
                Reason = "It is not in the playlist.",
            };

        try
        {
            await service.PlaylistItems.Delete(id).ExecuteAsync(ct);

            return new RemovalResult
            {
                PlaylistItemId = id,
                Title = item.Title,
                Removed = true,
            };
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // Already gone. Idempotent by design.
            return new RemovalResult
            {
                PlaylistItemId = id,
                Title = item.Title,
                Removed = true,
            };
        }
        catch (GoogleApiException ex)
        {
            return new RemovalResult
            {
                PlaylistItemId = id,
                Title = item.Title,
                Removed = false,
                Reason = Describe(ex),
                CanSucceedLater = CanSucceedLater(ex),
            };
        }
        catch (Exception ex)
            when (ex is HttpRequestException
                || (ex is OperationCanceledException && !ct.IsCancellationRequested)
            )
        {
            return new RemovalResult
            {
                PlaylistItemId = id,
                Title = item.Title,
                Removed = false,
                Reason = $"YouTube could not be reached: {ex.Message}",
                CanSucceedLater = true,
            };
        }
    }

    /// <summary>
    /// A failure of the moment, rather than one — like a 403 — that fails the same way for ever (#34).
    /// </summary>
    internal static bool CanSucceedLater(GoogleApiException e) =>
        (int)e.HttpStatusCode >= 500
        || e.Error?.Errors?.FirstOrDefault()?.Reason
            is "quotaExceeded"
                or "rateLimitExceeded"
                or "backendError"
                // "The operation was aborted": two changes to the playlist collided.
                or "SERVICE_UNAVAILABLE";

    /// <summary>
    /// Turns a Google API failure into something diagnosable. Every interesting way a delete
    /// can fail is a 403, so the <c>reason</c> code is what gets surfaced, not the HTTP status.
    /// </summary>
    private static string Describe(GoogleApiException e)
    {
        var reason = e.Error?.Errors?.FirstOrDefault()?.Reason;
        var message = e.Error?.Message ?? e.Message;

        return reason switch
        {
            null => message,

            // The token is valid but belongs to an account that does not own the playlist.
            "playlistItemsNotAccessible" or "playlistOperationUnsupported" or "forbidden" =>
                $"{reason}: the authorized account cannot modify this playlist. Check that "
                    + "consent was granted for the channel that owns it.",

            "insufficientPermissions" =>
                $"{reason}: the token was not granted the youtube scope. Use \"Forget access\" "
                    + "and grant again.",

            "quotaExceeded" or "rateLimitExceeded" =>
                $"{reason}: out of quota. Each delete costs 50 units of the daily 10,000.",

            _ => $"{reason}: {message}",
        };
    }
}

/// <summary>The outcome of removing one playlist item.</summary>
public sealed record RemovalResult
{
    public required string PlaylistItemId { get; init; }
    public required string Title { get; init; }
    public required bool Removed { get; init; }

    /// <summary>Why it was not removed. Null when it was.</summary>
    public string? Reason { get; init; }

    public bool CanSucceedLater { get; init; }
}
