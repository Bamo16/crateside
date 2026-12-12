using System.Text.RegularExpressions;
using Crateside.Core.Orchestration.Edits;

namespace Crateside.Core.Tracks;

/// <summary>What the header's search found: the capped rows, how many matched in all, and a link crateside lacks (#263).</summary>
public sealed record HeaderLookupResult(
    IReadOnlyList<TrackHit> Hits,
    bool NearMatches,
    int Total,
    string? NotInCrateside
)
{
    public bool HasMore => !NearMatches && Total > Hits.Count;
}

/// <summary>The header search's matcher, its rows' targets and the addresses they open (#263).</summary>
public static partial class HeaderLookup
{
    public static HeaderLookupResult Find(IEnumerable<TrackRow> rows, string query)
    {
        var term = query.Trim();

        if (term.Length is 0)
            return new([], false, 0, null);

        var found = rows.Search(term);
        var hits = found.Rows.Take(TrackPicker.Shown).Select(row => new TrackHit(row, true));

        if (found.NearMatches && IsLink(term))
            return new([], false, 0, term);

        return new([.. hits], found.NearMatches, found.Rows.Count, null);
    }

    /// <summary>A video ID, a YouTube link, a playlist link or any other web link, as opposed to words.</summary>
    public static bool IsLink(string text) =>
        text.Trim() is { Length: > 0 } term
        && (
            PlaylistExpander.IsPlaylistUrl(term)
            || (YouTubeUrl.TryGetVideoId(term, out _) && !PlainWord.IsMatch(term))
            || (
                Uri.TryCreate(term, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https"
            )
        );

    public static string SongHref(TrackRow row) => $"song/{Uri.EscapeDataString(row.TrackKey)}";

    public static string AllMatchesHref(string query) =>
        $"tracks?q={Uri.EscapeDataString(query.Trim())}";

    public static string AddHref(string link) => $"tracks?add={Uri.EscapeDataString(link.Trim())}";

    // An eleven-letter word is not a video ID.
    [GeneratedRegex("^[A-Za-z]?[a-z]+$")]
    private static partial Regex PlainWord { get; }
}
