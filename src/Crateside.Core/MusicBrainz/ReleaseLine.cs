using Crateside.Core.Imports;

namespace Crateside.Core.MusicBrainz;

/// <summary>Merges what a track's source said of its release with what MusicBrainz said, field by field (ADR 0118).</summary>
public static class ReleaseLine
{
    public const string FromMusicBrainz = "(from MusicBrainz)";

    private const int FirstRecordedYear = 1890;

    /// <summary>
    /// The release in short phrases for a header line: the source's album and label tag, and the year
    /// <see cref="YearOf"/> picks. A year filled from MusicBrainz says so.
    /// </summary>
    public static IReadOnlyList<string> Describe(
        Release? source,
        IEnumerable<int?> tagYears,
        ReleaseFill? fill,
        IEnumerable<int?>? typedYears = null
    )
    {
        var own = source ?? new Release();
        var year = YearOf(source, tagYears, fill, typedYears);
        var shown = year switch
        {
            { FromMusicBrainz: false, Year: var sourced } => own with
            {
                Year = sourced,
                YearKind = YearKind.Release,
            },
            { FromMusicBrainz: true } => own with { Year = null, YearKind = null },
            null => own,
        };

        return
        [
            .. shown.Describe(),
            .. new[]
            {
                year is { FromMusicBrainz: true } filled
                    ? $"{filled.Year} {FromMusicBrainz}"
                    : null,
                own is { Organization: { Length: > 0 } organization }
                    ? $"label {organization}"
                    : null,
            }.OfType<string>(),
        ];
    }

    /// <summary>
    /// The earliest release year among the source's, its files' tags and MusicBrainz's, a tie going
    /// to the source; an upload date is not a release year. A year the user typed into a file wins
    /// over all of them (ADR 0118).
    /// </summary>
    public static ReleaseYear? YearOf(
        Release? source,
        IEnumerable<int?> tagYears,
        ReleaseFill? fill,
        IEnumerable<int?>? typedYears = null
    )
    {
        var latest = DateTime.UtcNow.Year + 1;
        bool IsCredible(int? year) => year >= FirstRecordedYear && year <= latest;

        if (typedYears?.Where(IsCredible).Min() is { } typed)
            return new ReleaseYear(typed, false);

        var sourced = tagYears.Append(source?.ReleaseYear).Where(IsCredible).Min();

        return fill?.Year is { } filled
            && IsCredible(filled)
            && (sourced is null || filled < sourced)
                ? new ReleaseYear(filled, true)
            : sourced is { } own ? new ReleaseYear(own, false)
            : null;
    }
}

/// <summary>A release year and whether MusicBrainz is where it came from.</summary>
public sealed record ReleaseYear(int Year, bool FromMusicBrainz);
