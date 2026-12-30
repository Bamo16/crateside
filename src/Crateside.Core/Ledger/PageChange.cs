using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;

namespace Crateside.Core.Ledger;

/// <summary>A section's key in the baseline and in the newest reading; a null side states none.</summary>
public sealed record SectionChange(string? Section, string? Was, string? Now);

/// <summary>How a counted page's newest reading differs from its baseline (ADR 0132).</summary>
public sealed record PageChange(
    string Kind,
    IReadOnlyList<SectionChange> Sections,
    DateTimeOffset? EditedAt,
    string? Editor
)
{
    /// <summary>A key as the flag compares it: collapsed to major or minor, and its collection's Camelot number.</summary>
    private readonly record struct Stated(MusicKey Key, int Number);

    /// <summary>
    /// The change from <paramref name="baseline"/>, or from the judge's <paramref name="statement"/> where
    /// there is no reading to compare with; null when neither the keys nor the numbers differ.
    /// </summary>
    internal static PageChange? Between(
        PageReading newest,
        PageReading? baseline,
        string? statement,
        DateTimeOffset since
    )
    {
        // A page last edited before the baseline's time has not changed since.
        if (newest.Page.Tab?.LastEdited <= since)
            return null;

        var now = BySection(newest.Page);
        List<(string? Section, string Text, Stated Value)> was =
            baseline is not null ? BySection(baseline.Page)
            : Parse(statement) is { } said ? [(null, statement!, said)]
            : [];

        if (was is [] || now is [])
            return null;

        var (oldKeys, newKeys) = (Keys(was), Keys(now));
        var (oldNumbers, newNumbers) = (Numbers(was), Numbers(now));
        var changed = baseline is not null
            ? !oldKeys.SetEquals(newKeys) || !oldNumbers.SetEquals(newNumbers)
            : !newKeys.IsSubsetOf(oldKeys) || !newNumbers.IsSubsetOf(oldNumbers);

        if (!changed)
            return null;

        // A key stated once for the whole song is every section's old key; a section new to the page has none.
        var whole = was is [(null, _, _)] ? was[0] : ((string?, string Text, Stated Value)?)null;
        var pairs = now.Select(section =>
            {
                var same = was.FindIndex(old => old.Section == section.Section);
                var old = same >= 0 ? was[same] : whole;

                return (
                    section.Section,
                    WasText: old?.Text,
                    // For the kind, a new section is measured from the nearest key stated before.
                    Was: old?.Value ?? was.MinBy(entry => Weight(entry.Value, section.Value)).Value,
                    Now: section,
                    IsNew: old is null
                );
            })
            .Where(pair =>
                pair.IsNew
                    ? !was.Any(old => old.Value == pair.Now.Value)
                    : pair.Was != pair.Now.Value
            )
            .ToList();
        var (from, to) = pairs.Count is 0
            ? (was[0].Value, now[0].Value)
            : pairs
                .Select(pair => (pair.Was, pair.Now.Value))
                .MaxBy(pair => Weight(pair.Was, pair.Value));

        return new(
            Name(from, to),
            [.. pairs.Select(pair => new SectionChange(pair.Section, pair.WasText, pair.Now.Text))],
            newest.Page.Tab?.LastEdited,
            newest.Page.Tab?.LastEditor
        );
    }

    private static HashSet<MusicKey> Keys(List<(string?, string, Stated Value)> stated) =>
        [.. stated.Select(entry => entry.Value.Key)];

    private static HashSet<int> Numbers(List<(string?, string, Stated Value)> stated) =>
        [.. stated.Select(entry => entry.Value.Number)];

    private static List<(string? Section, string Text, Stated Value)> BySection(FetchedPage page) =>
        [
            .. page
                .Keys.Select(key => (key.Section, Text: key.Key, Value: Parse(key.Key)))
                .Where(entry => entry.Value is not null)
                .Select(entry => (entry.Section, entry.Text, entry.Value!.Value)),
        ];

    /// <summary>A scale with no diatonic collection, as its collapsed key.</summary>
    internal static string Plain(string text) =>
        text.Replace("harmonicMinor", "minor", StringComparison.OrdinalIgnoreCase)
            .Replace("phrygianDominant", "major", StringComparison.OrdinalIgnoreCase);

    private static Stated? Parse(string? text)
    {
        // A scale with no diatonic collection takes the collapsed key's number.
        var plain = text is null ? null : Plain(text);

        if (RecordTimeCheck.KeyOf(plain) is not { } key)
            return null;

        var number = LedgerVocabulary.ModalCenterOf(plain) is { } center
            ? ModeText.CamelotNumber(center)
            : int.Parse(key.CamelotCode[..^1]);

        return new(key, number);
    }

    private static int Steps(Stated was, Stated now)
    {
        var apart = Math.Abs(was.Number - now.Number);

        return Math.Min(apart, 12 - apart);
    }

    private static int Weight(Stated was, Stated now) =>
        was.Key == now.Key ? 0 : 1 + Steps(was, now);

    private static string Name(Stated was, Stated now) =>
        was.Key == now.Key
            ? "mode"
            : Steps(was, now) switch
            {
                0 => "relative key",
                1 => "one note apart",
                2 => "2 steps",
                _ => "3+ steps",
            };
}
