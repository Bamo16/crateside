using System.Text.RegularExpressions;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;

namespace Crateside.Core.Ledger;

/// <summary>How a page relates to the track's recording; it counts only once confirmed, with its keys moved by the shift (ADR 0132).</summary>
public sealed record PageRelation(RecordingRelation Relation, int Shift, bool Confirmed)
{
    /// <summary>A key as the page states it, moved by <see cref="Shift"/> to this track.</summary>
    public string Moved(string key) => RelatedPages.Moved(key, Shift);
}

/// <summary>The rows one edit of a page's related recording added and undid.</summary>
internal sealed record RelatedEdit(long? Added, IReadOnlyList<long> Undone);

internal static partial class RelatedPages
{
    /// <summary>Judge verdicts recorded before this carry no relation field (ADR 0132).</summary>
    public static readonly DateTimeOffset FieldsSince = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    /// <summary>A key as a page spells it, <paramref name="semitones"/> higher or lower.</summary>
    public static string Moved(string key, int semitones) =>
        semitones is 0 ? key
        : LedgerVocabulary.ModalCenterOf(key) is { } center ? center.Transposed(semitones).Name
        : RecordTimeCheck.KeyOf(key) is { } plain
            ? MusicKey.CenterOf(plain).Transposed(semitones).Collapsed
        : key;

    /// <summary>
    /// The relation an earlier judge verdict's own words give a page it cited: the page is filed under none
    /// of the track's artists, and the judge says the track samples or interpolates it, or is sped up.
    /// </summary>
    public static RecordingRelation? SaidBy(string url, string? artist, string text)
    {
        if (Filed.Match(url.ToLowerInvariant()) is not { Success: true } filed)
            return null;

        var under = Plain(filed.Groups["Artist"].Value);

        if (
            under.Length is 0
            || Credits
                .Split(artist ?? string.Empty)
                .Select(Plain)
                .Any(name => name.Length > 0 && (name.Contains(under) || under.Contains(name)))
        )
            return null;

        return Words.Match(text) switch
        {
            { Success: false } => null,
            var said when said.Value.StartsWith("interpolat", StringComparison.OrdinalIgnoreCase) =>
                RecordingRelation.Interpolation,
            var said when said.Value.StartsWith("sampl", StringComparison.OrdinalIgnoreCase) =>
                RecordingRelation.Sample,
            _ => RecordingRelation.SpeedUp,
        };
    }

    private static string Plain(string name) =>
        SourcePages.Slug(name).Replace("-", "", StringComparison.Ordinal);

    [GeneratedRegex(@"(?:theorytab/view|musicnotes\.com/sheetmusic)/(?<Artist>[^/]+)/")]
    private static partial Regex Filed { get; }

    [GeneratedRegex(@",|&|\s+(?:x|and|feat\.?|ft\.?)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Credits { get; }

    [GeneratedRegex(
        @"\binterpolat|\bsampl(?:es|ed|ing)\b|\bsped[- ]?up\b|\bspeed[- ]?up\b|\bnightcore\b",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Words { get; }
}
