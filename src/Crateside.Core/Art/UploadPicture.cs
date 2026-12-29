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

/// <summary>A YouTube upload's own picture, as <c>stemforge-cli cover</c> writes it (ADR 0130).</summary>
public sealed class UploadPicture(IProcessRunner processes, string stemforge = "stemforge-cli")
    : IUploadPicture
{
    private static readonly TimeSpan CommandLimit = TimeSpan.FromSeconds(60);

    public async Task<bool?> SaveAsync(string trackKey, string path, CancellationToken ct)
    {
        if (!YouTubeUrl.TryGetVideoId(trackKey, out var videoId) || videoId != trackKey)
            return false;

        var partial = $"{path}.tmp";

        try
        {
            // The full address, because a video ID may start with a dash.
            var outcome = await processes.RunAsync(
                new ProcessRequest(
                    stemforge,
                    ["cover", $"https://music.youtube.com/watch?v={videoId}", partial, "--json"]
                )
                {
                    Timeout = CommandLimit,
                },
                ct
            );

            // It exits 1 for both failures, so the answer is in the JSON.
            var answer = Read(outcome.StandardOutput);

            if (answer is true)
                File.Move(partial, path, overwrite: true);

            return answer;
        }
        catch (Exception ex)
            when (ex is IOException or Win32Exception
                || (ex is OperationCanceledException && !ct.IsCancellationRequested)
            )
        {
            return null;
        }
    }

    /// <summary>True when a picture was written, false for <c>NoPicture</c>, null for anything else.</summary>
    internal static bool? Read(string output)
    {
        var start = output.IndexOf('{');

        if (start < 0)
            return null;

        try
        {
            using var document = JsonDocument.Parse(output[start..]);
            var root = document.RootElement;

            if (root.TryGetProperty("succeeded", out var ok) && ok.ValueKind is JsonValueKind.True)
                return true;

            return
                root.TryGetProperty("reason", out var reason)
                && reason.ValueKind is JsonValueKind.String
                && reason.GetString() == "NoPicture"
                ? false
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
