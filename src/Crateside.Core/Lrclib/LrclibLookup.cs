using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Crateside.Core.Tracks;

namespace Crateside.Core.Lrclib;

/// <summary>What LRCLIB says of a track; <see cref="NoAnswer"/> means it could not be reached, which is worth asking again.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LrclibAnswer>))]
public enum LrclibAnswer
{
    Instrumental,
    HasLyrics,
    NotFound,
    NoAnswer,
}

/// <summary>
/// Asks LRCLIB whether a track is an instrumental before it is separated (#184, ADR 0117): the
/// exact entry first, then a search whose hits count only on the same artist and duration.
/// </summary>
public sealed partial class LrclibLookup
{
    public const string ClientName = "lrclib";

    /// <summary>How far a search hit's duration may be from the source's and still be the same recording.</summary>
    public const double DurationToleranceSeconds = 3;

    /// <summary>LRCLIB states no limit; one request a second is courtesy.</summary>
    public static readonly TimeSpan Pace = TimeSpan.FromSeconds(1);

    private readonly IHttpClientFactory _clients;
    private readonly TimeSpan _pace;

    public LrclibLookup(IHttpClientFactory clients)
        : this(clients, Pace) { }

    internal LrclibLookup(IHttpClientFactory clients, TimeSpan pace)
    {
        _clients = clients;
        _pace = pace;
    }

    [GeneratedRegex(
        @"
        \s*
        [\(\[]
            (
                Extended (\s+ (Version|Mix|Edit))?
                | Radio \s+ (Edit|Version|Mix)
                | Original (\s+ (Mix|Version))?
                | Album \s+ Version
                | Single \s+ (Version|Edit)
                | (\d{4} \s+)? Remaster(ed)? (\s+ \d{4})? (\s+ Version)?
                | Official \s+ (Audio|Video|Music \s+ Video)
            )
        [\)\]]
        \s*$
        ",
        RegexOptions.IgnoreCase
            | RegexOptions.IgnorePatternWhitespace
            | RegexOptions.ExplicitCapture
    )]
    private static partial Regex VersionTail { get; }

    public async Task<LrclibAnswer> AskAsync(
        string artist,
        string title,
        double durationSeconds,
        CancellationToken ct = default
    )
    {
        try
        {
            var duration = (int)Math.Round(durationSeconds);
            var exact = await GetAsync(
                $"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}&duration={duration}",
                LrclibJsonContext.Default.LrclibEntry,
                ct
            );

            // An exact hit decides alone.
            if (exact is { Instrumental: var instrumental })
                return instrumental ? LrclibAnswer.Instrumental : LrclibAnswer.HasLyrics;

            await Task.Delay(_pace, ct);

            var primary = ArtistCredit.Primary(artist);
            var hits = await GetAsync(
                $"https://lrclib.net/api/search?artist_name={Uri.EscapeDataString(primary)}&track_name={Uri.EscapeDataString(WithoutVersionTail(title))}",
                LrclibJsonContext.Default.ListLrclibEntry,
                ct
            );

            return Decide(hits ?? [], primary, durationSeconds);
        }
        catch (Exception ex)
            when (ex is HttpRequestException or TaskCanceledException or JsonException
                && !ct.IsCancellationRequested
            )
        {
            return LrclibAnswer.NoAnswer;
        }
    }

    /// <summary>The title with an edition's tail taken off; a remix's bracket is part of the song and stays.</summary>
    public static string WithoutVersionTail(string title) =>
        VersionTail.Replace(title, string.Empty);

    /// <summary>Instrumental only when every hit by the same artist at the source's duration says so (ADR 0117).</summary>
    private static LrclibAnswer Decide(
        IReadOnlyList<LrclibEntry> hits,
        string primary,
        double durationSeconds
    )
    {
        var counted = hits.Where(hit =>
                hit is { ArtistName: { } name, Duration: { } duration }
                && string.Equals(
                    ArtistCredit.Primary(name),
                    primary,
                    StringComparison.OrdinalIgnoreCase
                )
                && Math.Abs(duration - durationSeconds) <= DurationToleranceSeconds
            )
            .ToArray();

        return counted switch
        {
            [] => LrclibAnswer.NotFound,
            _ when counted.All(hit => hit.Instrumental) => LrclibAnswer.Instrumental,
            _ => LrclibAnswer.HasLyrics,
        };
    }

    /// <summary>The body, or null on a 404, which is how LRCLIB says it has no such entry.</summary>
    private async Task<T?> GetAsync<T>(
        string url,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type,
        CancellationToken ct
    )
        where T : class
    {
        using var response = await _clients.CreateClient(ClientName).GetAsync(url, ct);

        if (response.StatusCode is HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync(type, ct);
    }
}

/// <summary>One LRCLIB entry; its lyrics are never read.</summary>
public sealed record LrclibEntry
{
    public string? ArtistName { get; init; }
    public string? TrackName { get; init; }
    public double? Duration { get; init; }
    public bool Instrumental { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LrclibEntry))]
[JsonSerializable(typeof(List<LrclibEntry>))]
internal sealed partial class LrclibJsonContext : JsonSerializerContext { }
