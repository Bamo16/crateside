using Crateside.Core.Imports;

namespace Crateside.Core.MusicBrainz;

/// <summary>Merges what a track's source said of its release with what MusicBrainz said, field by field (ADR 0118).</summary>
public static class ReleaseLine
{
    public const string FromMusicBrainz = "(from MusicBrainz)";

    /// <summary>
    /// The release in short phrases for a header line: the source's value wins, an upload date counts
    /// as no year, and a field filled from MusicBrainz says so.
    /// </summary>
    public static IReadOnlyList<string> Describe(Release? source, ReleaseFill? fill)
    {
        var own = source ?? new Release();
        var filledYear = own.ReleaseYear is null && fill is { Year: { } };

        return
        [
            .. (filledYear ? own with { Year = null, YearKind = null } : own).Describe(),
            .. new[]
            {
                filledYear ? $"{fill!.Year} {FromMusicBrainz}" : null,
                own is { Organization: { Length: > 0 } organization } ? $"label {organization}"
                : fill is { Label: { Length: > 0 } label } ? $"label {label} {FromMusicBrainz}"
                : null,
            }.OfType<string>(),
        ];
    }
}
