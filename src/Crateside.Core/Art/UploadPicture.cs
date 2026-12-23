using System.ComponentModel;
using System.Text.Json;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Art;

public interface IUploadPicture
{
    /// <summary>Saves the upload's picture to <paramref name="path"/>: false when there is none, null when it could not be asked.</summary>
    Task<bool?> SaveAsync(string trackKey, string path, CancellationToken ct);
}

/// <summary>
/// A YouTube upload's own picture, named by yt-dlp's metadata (no audio) and fetched over HTTP (ADR 0130).
/// </summary>
public sealed class UploadPicture(
    PlaylistExpander tools,
    IProcessRunner processes,
    IHttpClientFactory clients
) : IUploadPicture
{
    private static readonly TimeSpan MetadataLimit = TimeSpan.FromSeconds(60);

    public async Task<bool?> SaveAsync(string trackKey, string path, CancellationToken ct)
    {
        if (!YouTubeUrl.TryGetVideoId(trackKey, out var videoId) || videoId != trackKey)
            return false;

        var (ytdlp, _) = await tools.YtdlpPathAsync(ct);

        if (ytdlp is null)
            return null;

        try
        {
            var outcome = await processes.RunAsync(
                new ProcessRequest(
                    ytdlp,
                    [
                        "-J",
                        "--no-playlist",
                        "--no-warnings",
                        "--ignore-no-formats-error",
                        "--",
                        $"https://music.youtube.com/watch?v={videoId}",
                    ]
                )
                {
                    Timeout = MetadataLimit,
                },
                ct
            );

            if (!outcome.Succeeded)
                return null;

            if (Pick(outcome.StandardOutput) is not { } url)
                return false;

            var bytes = await clients.CreateClient().GetByteArrayAsync(url, ct);
            await File.WriteAllBytesAsync($"{path}.tmp", bytes, ct);
            File.Move($"{path}.tmp", path, overwrite: true);

            return true;
        }
        catch (Exception ex)
            when (ex is IOException or Win32Exception or HttpRequestException or JsonException
                || (ex is OperationCanceledException && !ct.IsCancellationRequested)
            )
        {
            return null;
        }
    }

    /// <summary>The largest square picture of 300 to 1200 px (the music art), else the video's thumbnail.</summary>
    internal static string? Pick(string metadata)
    {
        using var document = JsonDocument.Parse(metadata);
        var root = document.RootElement;
        string? square = null;
        var best = 0;

        if (root.TryGetProperty("thumbnails", out var all))
            foreach (var thumbnail in all.EnumerateArray())
                if (
                    SideOf(thumbnail, "width") is { } width
                    && SideOf(thumbnail, "height") is { } height
                    && Math.Abs(width - height) <= height / 20
                    && width is >= 300 and <= 1200
                    && width > best
                )
                    (square, best) = (thumbnail.GetProperty("url").GetString(), width);

        return square
            ?? (root.TryGetProperty("thumbnail", out var fallback) ? fallback.GetString() : null);
    }

    private static int? SideOf(JsonElement thumbnail, string name) =>
        thumbnail.TryGetProperty(name, out var side) && side.ValueKind is JsonValueKind.Number
            ? side.GetInt32()
            : null;
}
