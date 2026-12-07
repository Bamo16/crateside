using Crateside.Core.Library;

namespace Crateside.Core.Tracks;

/// <summary>A row the search found, and whether the tool it was searched from can use it.</summary>
public sealed record TrackHit(TrackRow Row, bool Pickable);

public sealed record TrackHits(IReadOnlyList<TrackHit> Hits, bool NearMatches);

/// <summary>The result list a search box draws: the Tracks matcher's rows, capped, each marked pickable or not (#262).</summary>
public static class TrackPicker
{
    public const int Shown = 8;

    /// <summary><see cref="TrackSearch.Search"/>, the first <see cref="Shown"/> rows of it.</summary>
    public static TrackHits Find(
        IEnumerable<TrackRow> rows,
        string query,
        Func<TrackRow, bool> canPick
    )
    {
        var found = rows.Search(query);

        return new(
            [.. found.Rows.Take(Shown).Select(row => new TrackHit(row, canPick(row)))],
            found.NearMatches
        );
    }

    /// <summary>Rows a tool can use when it works from these songs, matched to a row by song identity.</summary>
    public static Func<TrackRow, bool> Pickable(IEnumerable<LibrarySong> songs)
    {
        var held = songs.Select(song => song.Song).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return row => held.Contains(row.Song);
    }
}
