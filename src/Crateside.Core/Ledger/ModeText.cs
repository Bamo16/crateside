using System.Diagnostics;
using System.Text.RegularExpressions;
using Crateside.Core.Pairing;

namespace Crateside.Core.Ledger;

/// <summary>The words that show a verdict's mode beside its tag (design handoff 17).</summary>
public static partial class ModeText
{
    /// <summary>The tag as the screen spells it: <c>A♯ min</c>.</summary>
    public static string Tag(TonalCenter center) =>
        $"{Tonic(center)} {(TonalCenter.IsMajor(center.Mode) ? "maj" : "min")}";

    /// <summary>The arrow's left half (<c>A Dorian</c>, <c>A mixed</c>), or null where the tag says it all.</summary>
    public static string? Lead(TonalCenter center, bool mixed) =>
        (center, mixed) switch
        {
            (_, true) => $"{Tonic(center)} mixed",
            ({ IsModal: true }, _) => $"{Tonic(center)} {center.Mode}",
            _ => null,
        };

    /// <summary><c>A Dorian → A min</c>, or null where the verdict is plain.</summary>
    public static string? Arrow(TonalCenter center, bool mixed) =>
        Lead(center, mixed) is { } lead ? $"{lead} → {Tag(center)}" : null;

    /// <summary>The abbreviation that sits after the tag on the Tracks row, or null where the verdict is plain.</summary>
    public static string? Abbreviation(TonalCenter center, bool mixed) =>
        (center.Mode, mixed) switch
        {
            (_, true) => "maj/min",
            (DiatonicMode.Dorian, _) => "Dor",
            (DiatonicMode.Phrygian, _) => "Phr",
            (DiatonicMode.Lydian, _) => "Lyd",
            (DiatonicMode.Mixolydian, _) => "Mixo",
            (DiatonicMode.Locrian, _) => "Loc",
            _ => null,
        };

    /// <summary>Why the tag says what it does, or null where the verdict is plain.</summary>
    public static string? Reason(TonalCenter center, bool mixed) =>
        (center, mixed) switch
        {
            (_, true) when TonalCenter.IsMajor(center.Mode) =>
                "Minor melody over major harmony; tagged by the harmony.",
            (_, true) => "Major melody over minor harmony; tagged by the harmony.",
            ({ IsModal: true }, _) =>
                $"{center.Mode} is a {(TonalCenter.IsMajor(center.Mode) ? "major" : "minor")} mode, so it is tagged by its tonic. Same notes as {SameNotes(center)}.",
            _ => null,
        };

    /// <summary>The major key with the same notes, named with its Camelot code: <c>G major (9B)</c>.</summary>
    public static string SameNotes(TonalCenter center) =>
        MusicKey.FromString(center.Collapsed) is { } tag
        && MusicKey.AllKeys.FirstOrDefault(key =>
            key.Mode is Mode.Major
            && key.Chromatic == (tag.Chromatic + ToParentMajor(center.Mode)) % 12
        )
            is { } parent
            ? $"{parent.ShortName} major ({parent.CamelotCode})"
            : center.Name;

    /// <summary>A source's stated key in full: <c>G Mixolydian</c> where it named a mode, else the key as it came.</summary>
    public static string? Stated(string? statesKey, string? statesMode) =>
        (statesKey?.Split(' '), Enum.TryParse<DiatonicMode>(statesMode, true, out var mode)) switch
        {
            ([var tonic, _], true) when new TonalCenter(tonic, mode) is { IsModal: true } center =>
                $"{Tonic(center)} {mode}",
            _ => statesKey,
        };

    /// <summary>
    /// What a source's own statement says beyond the key already shown from it, or null when it
    /// only repeats that key.
    /// </summary>
    public static string? Elaboration(string? statesKey, string? statesMode, string? states)
    {
        if (states is not { Length: > 0 })
            return null;

        var shown = Words(Stated(statesKey, statesMode)).ToHashSet();

        return Words(states).Any(word => !shown.Contains(word) && !Filler.Contains(word))
            ? states
            : null;
    }

    /// <summary>
    /// What a source covered and how its key relates to it. A source that covered only some
    /// sections is judged against those, so it never reads as a dissent from the song.
    /// </summary>
    public static SourceCoverage Coverage(
        IReadOnlyList<string>? covered,
        IReadOnlyList<Section> sections,
        TonalCenter? verdict,
        string? statesKey
    )
    {
        var theirs = covered is { Count: > 0 }
            ? sections
                .Where(section => covered.Contains(section.Label, StringComparer.OrdinalIgnoreCase))
                .ToList()
            : [];

        if (theirs.Count is 0 || theirs.Count == sections.Count)
            return new("whole song", verdict?.Collapsed, null);

        var only = $"{string.Join(" and ", theirs.Select(section => section.Label))} only";
        var against = theirs.Select(section => section.Center.Collapsed).Distinct().ToList();

        if (against is not [var key])
            return new(only, verdict?.Collapsed, null);

        var label = theirs[0].Label;
        var inTheirs = theirs[0].Center;
        var relation = (
            statesKey is { Length: > 0 },
            inTheirs == verdict,
            key.Equals(statesKey, StringComparison.OrdinalIgnoreCase)
        ) switch
        {
            (false, _, _) => null,
            (_, true, true) => $"agrees with the {label}",
            (_, false, true) => $"matches the {label}, not the song",
            _ => $"disagrees with the {label} ({Named(inTheirs)}), not the song",
        };

        return new(only, key, relation);
    }

    /// <summary>The Camelot code of the center's collapse, the key Ableton tags: <c>8A</c> for A minor and for A Dorian.</summary>
    public static string? Camelot(TonalCenter center) =>
        MusicKey.FromString(center.Collapsed)?.CamelotCode;

    /// <summary>A center by name, spelled for the screen: <c>A♯ Dorian</c>, <c>E minor</c>.</summary>
    public static string Named(TonalCenter center) =>
        $"{Tonic(center)} {(center.IsModal ? center.Mode : center.Collapsed.Split(' ')[1])}";

    /// <summary>
    /// What a hover on the Tracks row's key says: the arrow, the reason and the other centers.
    /// Null where there is nothing to add to the tag.
    /// </summary>
    public static string? Hover(LedgerRun run)
    {
        if (run.Center is not { } center)
            return null;

        var others = run
            .Sections.Where(section => section.Center != center)
            .Select(section => $"{Named(section.Center)} ({section.Label})")
            .ToList();

        string?[] parts =
        [
            Arrow(center, run.Mixed),
            Reason(center, run.Mixed),
            others.Count > 0 ? $"Also {string.Join(", ", others)}." : null,
        ];

        return string.Join(' ', parts.OfType<string>()) is { Length: > 0 } hover ? hover : null;
    }

    private static readonly HashSet<string> Filler = ["in", "key", "of", "the", "is", "song"];

    private static IEnumerable<string> Words(string? text) =>
        WordPattern
            .Matches((text ?? string.Empty).ToLowerInvariant().Replace('♯', '#').Replace('♭', 'b'))
            .Select(match =>
                match.Value switch
                {
                    "maj" => "major",
                    "min" => "minor",
                    var word => word,
                }
            );

    [GeneratedRegex(@"[\p{L}\p{N}#]+")]
    private static partial Regex WordPattern { get; }

    private static string Tonic(TonalCenter center) => center.Tonic.Replace('#', '♯');

    // Semitones from a mode's tonic up to the tonic of the major scale it shares notes with.
    /// <summary>The number of the collection a center's mode is in, on the Camelot wheel.</summary>
    internal static int CamelotNumber(TonalCenter center)
    {
        var parent = (center.Chromatic + ToParentMajor(center.Mode)) % 12;

        return int.Parse(
            MusicKey
                .AllKeys.Single(key => key.Mode is Mode.Major && key.Chromatic == parent)
                .CamelotCode[..^1]
        );
    }

    private static int ToParentMajor(DiatonicMode mode) =>
        mode switch
        {
            DiatonicMode.Ionian => 0,
            DiatonicMode.Dorian => 10,
            DiatonicMode.Phrygian => 8,
            DiatonicMode.Lydian => 7,
            DiatonicMode.Mixolydian => 5,
            DiatonicMode.Aeolian => 3,
            DiatonicMode.Locrian => 1,
            _ => throw new UnreachableException(),
        };
}

/// <param name="Covers">What the source covered: <c>whole song</c>, <c>chorus only</c>.</param>
/// <param name="JudgedAgainst">The key its stance is judged against: the verdict's, or the covered section's.</param>
/// <param name="Relation">How its key relates to what it covered, where that is not the whole song.</param>
public sealed record SourceCoverage(string Covers, string? JudgedAgainst, string? Relation);
