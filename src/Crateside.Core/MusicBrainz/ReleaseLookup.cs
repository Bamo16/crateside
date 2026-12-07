using System.Text.Json;
using Crateside.Core.Art;
using Crateside.Core.Tracks;

namespace Crateside.Core.MusicBrainz;

/// <summary>
/// Asks MusicBrainz which recording a track is and which release its song first came out on, then the
/// Cover Art Archive for that release's front cover (ADR 0118).
/// </summary>
public sealed class ReleaseLookup(
    IHttpClientFactory clients,
    MusicBrainzGate gate,
    CratesidePaths paths
)
{
    public const string ClientName = "release-lookup";

    private const string NoLabel = "[no label]";

    /// <summary>
    /// What MusicBrainz says of the track, with the cover saved; <see cref="ReleaseFillOutcome.NoAnswer"/>
    /// when a source could not be reached, which is worth asking again.
    /// </summary>
    public async Task<ReleaseFill> AskAsync(
        string trackKey,
        string artist,
        string title,
        TimeSpan duration,
        DateTimeOffset at,
        CancellationToken ct = default
    )
    {
        try
        {
            using var search = await SearchAsync(artist, title, ct);

            if (RecordingMatcher.Pick(search.RootElement, duration) is not { } picked)
                return new ReleaseFill(trackKey, ReleaseFillOutcome.NoMatch, at, 0);

            var match = picked;

            if (RecordingMatcher.EarlierQuery(picked) is { } earlierQuery)
            {
                using var earlier = await GetJsonAsync(
                    $"https://musicbrainz.org/ws/2/recording?query={Uri.EscapeDataString(earlierQuery)}&limit=100&fmt=json",
                    ct
                );

                match = RecordingMatcher.Original(picked, earlier.RootElement);
            }

            var label = match.Release is { } release ? await LabelOfAsync(release.Id, ct) : null;
            var cover = match.Release is { } front
                ? await SaveCoverAsync(trackKey, front.Id, ct)
                : null;

            return new ReleaseFill(
                trackKey,
                ReleaseFillOutcome.Filled,
                at,
                0,
                match.RecordingId,
                match.Release?.Id,
                match.Year,
                label,
                match.Release?.Type,
                cover
            );
        }
        catch (Exception ex)
            when (ex is HttpRequestException or TaskCanceledException or JsonException
                && !ct.IsCancellationRequested
            )
        {
            return new ReleaseFill(trackKey, ReleaseFillOutcome.NoAnswer, at, 0);
        }
    }

    private async Task<JsonDocument> SearchAsync(string artist, string title, CancellationToken ct)
    {
        var wanted = NameMatch.WithoutBrackets(title) is { Length: > 0 } bare ? bare : title;
        var query = Uri.EscapeDataString(
            $"recording:\"{Quoted(wanted)}\" AND artist:\"{Quoted(ArtistCredit.Primary(artist))}\""
        );

        return await GetJsonAsync(
            $"https://musicbrainz.org/ws/2/recording?query={query}&limit=10&fmt=json",
            ct
        );
    }

    private async Task<string?> LabelOfAsync(string releaseId, CancellationToken ct)
    {
        using var release = await GetJsonAsync(
            $"https://musicbrainz.org/ws/2/release/{releaseId}?inc=labels&fmt=json",
            ct
        );

        return release.RootElement.TryGetProperty("label-info", out var infos)
            ? infos
                .EnumerateArray()
                .Select(info =>
                    info.TryGetProperty("label", out var label)
                    && label.ValueKind is JsonValueKind.Object
                    && label.TryGetProperty("name", out var name)
                        ? name.GetString()
                        : null
                )
                .FirstOrDefault(name => name is { Length: > 0 } && name != NoLabel)
            : null;
    }

    /// <summary>The cover's file name in the covers folder; null when the release has no front cover.</summary>
    private async Task<string?> SaveCoverAsync(
        string trackKey,
        string releaseId,
        CancellationToken ct
    )
    {
        using var response = await clients
            .CreateClient(ClientName)
            .GetAsync($"https://coverartarchive.org/release/{releaseId}/front-500", ct);

        if (response.StatusCode is System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        var fileName = CoverFileName(trackKey);
        var path = Path.Combine(paths.CoversFolder, fileName);
        var temp = $"{path}.tmp";

        Directory.CreateDirectory(paths.CoversFolder);
        await File.WriteAllBytesAsync(temp, await response.Content.ReadAsByteArrayAsync(ct), ct);
        File.Move(temp, path, overwrite: true);

        return fileName;
    }

    public static string CoverFileName(string trackKey) =>
        $"{CoverArt.FileNameOf(trackKey)}.mb.jpg";

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        await gate.WaitAsync(ct);

        using var response = await clients.CreateClient(ClientName).GetAsync(url, ct);

        response.EnsureSuccessStatusCode();

        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(ct),
            cancellationToken: ct
        );
    }

    private static string Quoted(string text) => text.Replace("\"", string.Empty);
}
