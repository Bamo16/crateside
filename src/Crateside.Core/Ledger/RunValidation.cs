using System.Text.RegularExpressions;

namespace Crateside.Core.Ledger;

/// <summary>The contract for a run: what is repaired on the way in, and what is refused.</summary>
internal static partial class RunValidation
{
    private static readonly HashSet<string> ChordRecognizerHosts = ["chordify.net", "chordu.com"];

    private const int TonicCheckWords = 70;
    private const int ReasoningWords = 100;
    private const int ReasoningParagraphs = 2;
    private const int MaxCandidates = 3;

    private static readonly HashSet<string> InputKinds = ["full_mix", "instrumental", "vocal"];

    /// <summary>Text repaired, links split from their provenance, and each source's key in the ledger's spelling.</summary>
    public static RunRecord Normalize(RunRecord run) =>
        run with
        {
            Song = LedgerVocabulary.RepairText(run.Song.Trim()),
            Artist = Repaired(run.Artist),
            Title = Repaired(run.Title),
            SourceUrl = run.SourceUrl?.Trim() is { Length: > 0 } url ? url : null,
            Sections =
            [
                .. run.Sections.Select(section => section with { Label = section.Label.Trim() }),
            ],
            Sources = [.. run.Sources.Select(Normalize)],
            Direction = Blank(run.Direction),
            TonicCheck = Blank(run.TonicCheck),
            Reasoning = Blank(run.Reasoning),
            WithheldReasoning = Blank(run.WithheldReasoning),
            Candidates =
            [
                .. run.Candidates.Where(candidate => !IsVerdictKey(candidate, run.Center)),
            ],
        };

    /// <summary>What the judge's text overran or repeated, one line each, for the log; nothing here refuses the run (ADR 0064).</summary>
    public static IEnumerable<string> Notes(RunRecord run)
    {
        if (Words(run.TonicCheck) is > TonicCheckWords and var tonicWords)
            yield return $"tonicCheck is {tonicWords} words; the budget is {TonicCheckWords}";

        if (Words(run.Reasoning) is > ReasoningWords and var reasoningWords)
            yield return $"reasoning is {reasoningWords} words; the budget is {ReasoningWords}";

        if (Paragraphs(run.Reasoning) is > ReasoningParagraphs and var paragraphs)
            yield return $"reasoning is {paragraphs} paragraphs; the budget is {ReasoningParagraphs}";

        if (run.Candidates.Count > MaxCandidates)
            yield return $"{run.Candidates.Count} candidates; the budget is {MaxCandidates}";

        foreach (var section in run.Sections.Where(section => section.Start is null))
            yield return $"section {section.Label} has no start time; kept without one";

        foreach (var candidate in run.Candidates)
        {
            if (IsVerdictKey(candidate, run.Center))
                yield return $"candidate {candidate.Key} is the verdict's own key; dropped";
            else if (Sentences(candidate.Why) > 1)
                yield return $"candidate {candidate.Key} takes more than one sentence";
        }

        foreach (var window in run.Windows.Where(window => Sentences(window.Why) > 1))
            yield return $"window {window.Name} has a why of more than one sentence";
    }

    /// <summary>Why the run cannot be stored, or null. Refused only where a wrong value is worse than no run.</summary>
    public static RecordOutcome.Refused? Refusal(RunRecord run)
    {
        if (run.Song.Length is 0)
            return new("song", "a song identity is required");

        if (Damaged(run) is { } field)
            return new(
                field,
                "this arrived mis-encoded and could not be repaired; write the file as UTF-8"
            );

        if (run is { Confidence: KeyConfidence.Unknown, Center: null })
            return new(
                "confidence",
                $"expected {string.Join(" | ", LedgerVocabulary.Confidences)}"
            );

        if (run is { Confidence: not KeyConfidence.Withheld, Center: null })
            return new("center", "a tonal center is required unless the verdict is WITHHELD");

        if (run is { Center: { } center } && !TonalCenter.Tonics.Contains(center.Tonic))
            return new("center.tonic", $"{center.Tonic} is not a tonic in the ledger's spelling");

        if (run is { SourceUrl: null, LocalSource: false })
            return new(
                "source_url",
                "the URL this run's audio came from; say local_source for a file with none"
            );

        if (run is { SourceUrl: { } url } && !IsHttp(url) && !TrackKeys.IsProvenance(url))
            return new("source_url", $"{url} is not an http(s) URL or a track:<key>");

        if (run is { InputKind: { } kind } && !InputKinds.Contains(kind))
            return new("input_kind", $"expected {string.Join(" | ", InputKinds)}");

        foreach (var section in run.Sections)
        {
            if (section.Label.Length is 0)
                return new("sections", "every section needs a label");

            if (section is { Start: < 0 })
                return new(
                    "sections",
                    $"{section.Label}: a start of {section.Start} s is before the track"
                );

            if (!TonalCenter.Tonics.Contains(section.Center.Tonic))
                return new(
                    "sections",
                    $"{section.Label}: {section.Center.Tonic} is not a tonic in the ledger's spelling"
                );
        }

        if (run.Sources.Any(source => source.Kind is SourceKind.Unknown or SourceKind.Unclassified))
            return new(
                "sources.kind",
                "expected authoritative | corroborating | algorithmic | chord_recognizer | ear"
            );

        foreach (var window in run.Windows)
        {
            if (window.Start < 0 || window.End <= window.Start)
                return new(
                    "windows",
                    $"{window.Start}–{window.End} s is not a stretch of the track"
                );
        }

        return null;
    }

    public static bool IsHttp(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var link) && link.Scheme is "http" or "https";

    private static bool IsVerdictKey(RunCandidate candidate, TonalCenter? center) =>
        center is not null
        && (
            center.IsModal
                ? candidate.Key.Replace('♯', '#').Trim()
                : LedgerVocabulary.NormalizeKey(candidate.Key)
        )?.Equals(center.Name, StringComparison.OrdinalIgnoreCase)
            is true;

    private static int Words(string? text) =>
        text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length ?? 0;

    private static int Paragraphs(string? text) =>
        text is null ? 0 : ParagraphBreak.Split(text.Trim()).Length;

    private static int Sentences(string? text) =>
        text is null ? 0 : SentenceBreak.Split(text.Trim()).Length;

    [GeneratedRegex(
        @"
s*
"
    )]
    private static partial Regex ParagraphBreak { get; }

    [GeneratedRegex(@"(?<=[.!?])s+(?=[A-Z])")]
    private static partial Regex SentenceBreak { get; }

    private static RunSource Normalize(RunSource source)
    {
        var (url, via) = LedgerVocabulary.SplitUrl(source.Url);

        return source with
        {
            Url = url,
            Via = Blank(source.Via) ?? via,
            // The hard rule beats anything written about the source: a chord recognizer's key
            // may never support a verdict.
            Kind =
                Host(url) is { } host && ChordRecognizerHosts.Contains(host)
                    ? SourceKind.ChordRecognizer
                    : source.Kind,
            StatesKey =
                LedgerVocabulary.NormalizeKey(source.StatesKey)
                ?? LedgerVocabulary.NormalizeKey(source.States)
                ?? LedgerVocabulary.CollapseModalStatement(source.States),
            StatesMode = source.StatesMode ?? ModeStated(source.States),
            Note = Blank(source.Note),
            Sections = source.Sections is { } sections
                ? [.. sections.Select(label => label.Trim()).Where(label => label.Length > 0)]
                : null,
        };
    }

    /// <summary>A mode the prose names with its tonic (<c>E Mixolydian</c>); a bare word is not enough.</summary>
    private static DiatonicMode? ModeStated(string? states) =>
        LedgerVocabulary.CollapseModalStatement(states) is null
            ? null
            : LedgerVocabulary.ParseMode(states);

    private static string? Damaged(RunRecord run) =>
        new (string Field, string? Text)[]
        {
            ("song", run.Song),
            ("artist", run.Artist),
            ("title", run.Title),
        }
            .FirstOrDefault(name => name.Text is { } text && LedgerVocabulary.IsDamaged(text))
            .Field;

    private static string? Host(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out var link)
            ? link.Host.ToLowerInvariant().Replace("www.", string.Empty)
            : null;

    private static string? Repaired(string? text) =>
        Blank(text) is { } kept ? LedgerVocabulary.RepairText(kept) : null;

    private static string? Blank(string? text) =>
        text?.Trim() is { Length: > 0 } kept ? kept : null;
}
