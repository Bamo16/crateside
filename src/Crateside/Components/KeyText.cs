using Crateside.Core.Ledger;
using Crateside.Core.Pairing;

namespace Crateside.Components;

/// <summary>How a verdict's key and confidence read on screen.</summary>
public static class KeyText
{
    // The ledger spells keys in ASCII so they survive a filename. The screen is not one.
    public static string? Spell(string? key) =>
        key
            ?.Replace("#", "♯", StringComparison.Ordinal)
            .Replace(" major", " maj", StringComparison.Ordinal)
            .Replace(" minor", " min", StringComparison.Ordinal);

    /// <summary>The Camelot code of a key as the ledger names it (<c>G minor</c>, always a collapse): <c>6A</c>; null for no key.</summary>
    public static string? Camelot(string? key) => MusicKey.FromString(key)?.CamelotCode;

    public static string Confidence(KeyConfidence confidence) =>
        confidence is KeyConfidence.Unknown ? "—" : confidence.ToString().ToUpperInvariant();

    public static string BasisWord(string? word) => word ?? "—";

    /// <summary>What a verdict rests on, one reading per line: each detector, the pages, the maintainer's ear, the corpus rank.</summary>
    public static IReadOnlyList<string> BasisReadings(VerdictBasis basis) =>
        [
            .. basis.Readings.Select(reading =>
                $"{reading.Name}: {(reading.Stance is DetectorStance.Unread ? "never read it" : $"{Spell(reading.Key)}{(reading.Confidence is { } r ? $" ({r:0.00})" : "")}, {reading.Stance.ToString().ToLowerInvariant()}")}"
            ),
            .. basis.Pages.Select(page =>
                $"{(page.IsCounted ? page.Why : $"{page.Why}, shown, not counted")}: {(page.Stance is PageStance.Agrees ? "agrees" : $"states {page.Written ?? Spell(page.StatedKey)}")}"
            ),
            .. basis.YourEar is { } ear ? (string[])[$"your ear: {ear}"] : [],
            .. basis.Corpus is { } corpus
                ? (string[])
                    [
                        $"as keydetect-harness would rank these pages: {corpus.ToString().ToLowerInvariant()}",
                    ]
                : [],
        ];

    /// <summary>The caption under the song page's confidence word: the basis word, or the outcome of a withheld verdict.</summary>
    public static string BasisCaption(LedgerRun? verdict) =>
        verdict?.Basis is { Word: { } word } ? word
        : verdict is { Confidence: KeyConfidence.Withheld } ? "no single key"
        : "not judged";

    /// <summary>The share card's confidence: the band, or "your call".</summary>
    public static string ShareHeadline(DecidedBy? by, KeyConfidence confidence) =>
        by is DecidedBy.Person ? Byline(DecidedBy.Person) : Confidence(confidence);

    /// <summary>Who made the verdict, in a few words.</summary>
    public static string Byline(DecidedBy by) =>
        by switch
        {
            DecidedBy.Person => "your call",
            DecidedBy.Rules => "ruled by crateside",
            _ => "judged",
        };

    public static string ConfidenceTone(KeyConfidence confidence) =>
        confidence switch
        {
            KeyConfidence.High => "high",
            KeyConfidence.Medium => "medium",
            KeyConfidence.Low or KeyConfidence.Withheld => "weak",
            _ => "none",
        };
}
