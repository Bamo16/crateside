using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Crateside.Core.MusicBrainz;

/// <summary>The recording a track is, its first release year, and the release to take the label and cover from.</summary>
/// <param name="Song">The song to look for earlier recordings of; null when the recording is a take of its own (live, a remix).</param>
public sealed record RecordingMatch(
    string RecordingId,
    int? Year,
    MatchedRelease? Release,
    SongCredit? Song = null
);

/// <summary>A release a recording is on, as a search hit lists it.</summary>
public sealed record MatchedRelease(string Id, string? Date, string? Type, bool IsPlain = true);

/// <summary>A recording's title and the ids of the artists credited on it.</summary>
public sealed record SongCredit(string Title, IReadOnlyList<string> ArtistIds);

/// <summary>Picks the search hit that is the track by its length, and dates it by its song's first plain release (ADR 0118).</summary>
public static partial class RecordingMatcher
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
                EarliestOfficial(hit),
                IsOwnTake(hit) ? null : SongOf(hit)
            )
            : null;
    }

    /// <summary>The search for recordings of the match's song first released by the end of its year; null when there is none to make.</summary>
    public static string? EarlierQuery(RecordingMatch match) =>
        match is { Song: { ArtistIds: [var artist, ..] } song, Year: { } year }
            ? $"recording:\"{RemasterNote.Replace(song.Title, string.Empty).Replace("\"", string.Empty)}\" AND arid:{artist} AND firstreleasedate:[* TO {year}-12-31]"
            : null;

    /// <summary>
    /// The match dated by its song's first official album, single or EP, among the recordings in
    /// <paramref name="earlier"/> with the same title and artists that are not a take of their own.
    /// </summary>
    public static RecordingMatch Original(RecordingMatch match, JsonElement earlier)
    {
        if (
            match is not { Song: { } song, Year: { } year }
            || !earlier.TryGetProperty("recordings", out var recordings)
        )
            return match;

        var first = recordings
            .EnumerateArray()
            .Where(hit => !IsOwnTake(hit) && SongOf(hit) is { } other && IsSame(other, song))
            .Select(hit => (Year: YearOf(hit), Release: EarliestOfficial(hit)))
            .Where(original => original is { Year: not null, Release.IsPlain: true })
            .OrderBy(original => original.Year)
            .ThenBy(original => original.Release!.Date ?? "9999", StringComparer.Ordinal)
            .FirstOrDefault();

        return first is { Year: { } firstYear, Release: { } release } && firstYear < year
            ? match with
            {
                Year = firstYear,
                Release = release,
            }
            : match;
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
                .Select(ReleaseOf)
                .OrderBy(release => release.IsPlain ? 0 : 1)
                .ThenBy(release => release.Date ?? "9999", StringComparer.Ordinal)
                .FirstOrDefault()
            : null;

    private static MatchedRelease ReleaseOf(JsonElement release) =>
        new(
            release.GetProperty("id").GetString()!,
            release.TryGetProperty("date", out var date) && date.GetString() is { Length: > 0 } day
                ? day
                : null,
            release.TryGetProperty("release-group", out var group)
            && group.TryGetProperty("primary-type", out var type)
                ? type.GetString()
                : null,
            IsPlain(release)
        );

    private static bool IsPlain(JsonElement release) =>
        release.TryGetProperty("release-group", out var group)
        && group.TryGetProperty("primary-type", out var type)
        && AlbumTypes.Contains(type.GetString())
        && !(
            group.TryGetProperty("secondary-types", out var secondary)
            && secondary.GetArrayLength() > 0
        );

    private static SongCredit? SongOf(JsonElement hit) =>
        hit.TryGetProperty("title", out var title)
        && title.GetString() is { Length: > 0 } name
        && hit.TryGetProperty("artist-credit", out var credit)
            ? new SongCredit(
                name,
                [
                    .. credit
                        .EnumerateArray()
                        .Select(part =>
                            part.TryGetProperty("artist", out var artist)
                            && artist.TryGetProperty("id", out var id)
                                ? id.GetString()
                                : null
                        )
                        .OfType<string>(),
                ]
            )
            : null;

    private static bool IsSame(SongCredit found, SongCredit wanted) =>
        found.ArtistIds.SequenceEqual(wanted.ArtistIds, StringComparer.Ordinal)
        && Folded(found.Title) is { Length: > 0 } title
        && title == Folded(wanted.Title);

    /// <summary>The title in lowercase letters and digits with a remaster note dropped; a remix or version note stays.</summary>
    private static string Folded(string title) =>
        new string([
            .. RemasterNote
                .Replace(title, string.Empty)
                .Normalize(NormalizationForm.FormD)
                .Where(char.IsLetterOrDigit),
        ]).ToLowerInvariant();

    /// <summary>A live, acoustic, demo, karaoke, instrumental or remixed take, dated by itself; another mix of the same take is not.</summary>
    private static bool IsOwnTake(JsonElement hit) =>
        hit.TryGetProperty("disambiguation", out var note)
        && note.GetString() is { Length: > 0 } text
        && OwnTake.IsMatch(text);

    [GeneratedRegex(
        @"\b(live|acoustic|demo|karaoke|instrumental|remix|cover|unplugged|rehearsal|re-?recorded)\b",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex OwnTake { get; }

    [GeneratedRegex(
        @"\s*(\([^)]*remaster[^)]*\)|\[[^\]]*remaster[^\]]*\]|\s-\s.*remaster.*$)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex RemasterNote { get; }
}
