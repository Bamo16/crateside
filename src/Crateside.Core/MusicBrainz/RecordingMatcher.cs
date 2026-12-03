using System.Globalization;
using System.Text.Json;

namespace Crateside.Core.MusicBrainz;

/// <summary>The recording a track is, its first release year, and the release to take the label and cover from.</summary>
public sealed record RecordingMatch(string RecordingId, int? Year, MatchedRelease? Release);

/// <summary>A release a recording is on, as a search hit lists it.</summary>
public sealed record MatchedRelease(string Id, string? Date, string? Type);

/// <summary>Picks the search hit that is the track, by its length (ADR 0118).</summary>
public static class RecordingMatcher
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(3);

    private static readonly string[] AlbumTypes = ["Album", "Single", "EP"];

    /// <summary>The highest-scoring hit within three seconds of <paramref name="duration"/>; a hit with no length never matches.</summary>
    public static RecordingMatch? Pick(JsonElement search, TimeSpan duration)
    {
        if (!search.TryGetProperty("recordings", out var recordings))
            return null;

        var best = recordings
            .EnumerateArray()
            .Select(hit => (Hit: hit, Gap: GapOf(hit, duration)))
            .Where(candidate => candidate.Gap <= Tolerance)
            .OrderByDescending(candidate => ScoreOf(candidate.Hit))
            .ThenBy(candidate => candidate.Gap)
            .Select(candidate => (JsonElement?)candidate.Hit)
            .FirstOrDefault();

        return best is { } hit
            ? new RecordingMatch(
                hit.GetProperty("id").GetString()!,
                YearOf(hit),
                EarliestOfficial(hit)
            )
            : null;
    }

    private static TimeSpan GapOf(JsonElement hit, TimeSpan duration) =>
        hit.TryGetProperty("length", out var length) && length.TryGetInt64(out var ms)
            ? (TimeSpan.FromMilliseconds(ms) - duration).Duration()
            : TimeSpan.MaxValue;

    private static int ScoreOf(JsonElement hit) =>
        hit.TryGetProperty("score", out var score) && score.TryGetInt32(out var value) ? value : 0;

    private static int? YearOf(JsonElement hit) =>
        hit.TryGetProperty("first-release-date", out var first)
        && first.GetString() is { Length: >= 4 } date
        && int.TryParse(date.AsSpan(0, 4), CultureInfo.InvariantCulture, out var year)
            ? year
            : null;

    /// <summary>The earliest official release, an album, single or EP before a compilation or a live release.</summary>
    private static MatchedRelease? EarliestOfficial(JsonElement hit) =>
        hit.TryGetProperty("releases", out var releases)
            ? releases
                .EnumerateArray()
                .Where(release =>
                    release.TryGetProperty("status", out var status)
                    && status.GetString() is "Official"
                )
                .Select(release => (Release: ReleaseOf(release), IsPlain: IsPlain(release)))
                .OrderBy(candidate => candidate.IsPlain ? 0 : 1)
                .ThenBy(candidate => candidate.Release.Date ?? "9999", StringComparer.Ordinal)
                .Select(candidate => candidate.Release)
                .FirstOrDefault()
            : null;

    private static MatchedRelease ReleaseOf(JsonElement release) =>
        new(
            release.GetProperty("id").GetString()!,
            release.TryGetProperty("date", out var date) ? date.GetString() : null,
            release.TryGetProperty("release-group", out var group)
            && group.TryGetProperty("primary-type", out var type)
                ? type.GetString()
                : null
        );

    private static bool IsPlain(JsonElement release) =>
        release.TryGetProperty("release-group", out var group)
        && group.TryGetProperty("primary-type", out var type)
        && AlbumTypes.Contains(type.GetString())
        && !(
            group.TryGetProperty("secondary-types", out var secondary)
            && secondary.GetArrayLength() > 0
        );
}
