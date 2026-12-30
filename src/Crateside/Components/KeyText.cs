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

    // "not sure" is kept together, so a word too long for its column breaks before it.
    public static string BasisWord(string? word) =>
        word?.Replace("not sure", "not\u00a0sure", StringComparison.Ordinal) ?? "—";

    /// <summary>What the basis word means, for someone who has never seen the app; null where there is no word.</summary>
    public static string? BasisExplanation(VerdictBasis? basis)
    {
        const string NotSure = ", not sure";

        if (basis?.Word is not { } word)
            return null;

        var unsure = word.EndsWith(NotSure, StringComparison.Ordinal);
        var meaning = (unsure ? word[..^NotSure.Length] : word) switch
        {
            "page-backed" =>
                "A web page with the song's key or chords, such as Hooktheory or published sheet music, agrees with this key.",
            "detectors only" =>
                "No web page reliable enough to count confirms this key. It comes from programs that work out the key from the audio.",
            "mixed evidence" =>
                "Some of the evidence points to another key, or too few of the programs that read the audio agree. The judge weighed it all and chose this one.",
            _ => "You set this key.",
        };

        return !unsure ? meaning
            : basis.NotSure ? $"{meaning} You marked it as not sure."
            : $"{meaning} The evidence is too weak to tag it today, but it was already tagged, so it keeps its tag.";
    }

    public const string BasisColumn =
        "What each key rests on: page-backed, detectors only, mixed evidence or your call, with “not sure” added where that applies. Hover a word to read what it means.";

    /// <summary>What a verdict rests on, one reading per line: each detector, the pages, the maintainer's ear, the corpus rank.</summary>
    public static IReadOnlyList<string> BasisReadings(VerdictBasis basis) =>
        [
            .. basis.Readings.Select(reading =>
                $"{reading.Name}: {(reading.Stance is DetectorStance.Unread ? "never read it" : $"{Spell(reading.Key)}{(reading.Confidence is { } r ? $" ({r:0.00})" : "")}, {(reading.Stance is DetectorStance.Agrees ? "agrees" : "disagrees")}")}"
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
