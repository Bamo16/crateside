namespace Crateside.Core.MusicBrainz;

/// <summary>The years a track's files were given by something other than the user (ADR 0118).</summary>
/// <param name="AtDownload">
/// Recorded as the files arrived, so that no year then means none was written; a track first seen
/// with files already there cannot say that.
/// </param>
public sealed record TrackYears(IReadOnlySet<int> Written, bool AtDownload)
{
    /// <summary>The year, where it can be shown that the user typed it; null otherwise.</summary>
    public int? Typed(int? year) =>
        (AtDownload || Written.Count > 0) && year is { } found && !Written.Contains(found)
            ? found
            : null;
}
