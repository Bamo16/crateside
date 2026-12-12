using System.Text.Json.Nodes;
using Crateside.Core.Ledger;
using Crateside.Core.Pairing;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>What a verdict must be able to show for itself before it is recorded (ADR 0069).</summary>
internal static class RecordTimeCheck
{
    private const int BackersNeeded = 2;

    private static readonly string[] KeyProperties = ["key", "key_alt", "recommended"];
    private static readonly string[] Detectors = ["ffmpeg_keydetect", "madmom", "essentia_edma"];

    /// <summary>Why the center's key is nowhere in what the session was given or wrote, or null.</summary>
    public static string? UnfoundKey(RunRecord run, IReadOnlyList<SiteLookup> lookups)
    {
        if (run.Center is not { } center)
            return null;

        var key = MusicKey.Of(center);
        var known = EvidenceKeys(run.Evidence)
            .Concat(lookups.SelectMany(PageKeys))
            .Concat(run.Candidates.Select(candidate => KeyOf(candidate.Key)))
            .Concat(run.Sources.SelectMany(SourceKeys))
            .Concat(run.Sections.Select(section => MusicKey.Of(section.Center)));

        return known.Contains(key)
            ? null
            : $"center: {center.Name} appears nowhere in the evidence, the pages, the sources or "
                + "your candidates. Judge a key the evidence holds, or withhold.";
    }

    /// <summary>Why a primary center that only an unbacked whole-file read holds is refused once windows were judged, or null (ADR 0095).</summary>
    public static string? PrimaryOutsideWindows(RunRecord run, EarWeight ear)
    {
        if (
            run
            is not {
                Confidence: not KeyConfidence.Withheld,
                Center: { } center,
                Windows.Count: > 0
            }
        )
            return null;

        var key = MusicKey.Of(center);

        return
            SectionSupports
                .Readings(run)
                .Any(reading => reading.Algorithms.Any(result => KeyOf(result.Key) == key))
            || run.Sources.Any(source => AgreesAsHuman(source, key, ear))
            || EvidenceDetectors(run.Evidence, key) >= BackersNeeded
            ? null
            : $"center: {center.Name} is no center a window read, no human source states it, and "
                + "only an unbacked whole-file read holds it. Judge a center the windows or a "
                + "source hold, or withhold.";
    }

    private static bool AgreesAsHuman(RunSource source, MusicKey key, EarWeight ear) =>
        (
            source.Kind is SourceKind.Authoritative or SourceKind.Corroborating
            || source is { Kind: SourceKind.Ear } && ear is EarWeight.HumanSource
        )
        && KeyOf(source.StatesKey) == key;

    private static int EvidenceDetectors(string? evidence, MusicKey key) =>
        Parse(evidence) is { } root && root["algorithms"] is JsonObject algorithms
            ? Detectors.Count(name => KeyOf(algorithms[name]?["key"]?.GetValue<string>()) == key)
            : 0;

    /// <summary>The keys the detectors read in an evidence report, whole-track and window.</summary>
    internal static IEnumerable<MusicKey> DetectedKeys(string? evidence) =>
        Parse(evidence) is { } root ? Walk(root).OfType<MusicKey>() : [];

    private static IEnumerable<MusicKey?> EvidenceKeys(string? evidence) =>
        Parse(evidence) is { } root ? Walk(root) : [];

    private static IEnumerable<MusicKey?> Walk(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject properties:
                foreach (var (name, value) in properties)
                {
                    if (
                        KeyProperties.Contains(name)
                        && value is JsonValue text
                        && text.TryGetValue<string>(out var spelled)
                    )
                        yield return KeyOf(spelled);
                    else
                    {
                        foreach (var inner in Walk(value))
                            yield return inner;
                    }
                }

                break;

            case JsonArray items:
                foreach (var item in items)
                {
                    foreach (var inner in Walk(item))
                        yield return inner;
                }

                break;
        }
    }

    private static IEnumerable<MusicKey?> PageKeys(SiteLookup lookup) =>
        lookup.Pages.SelectMany(page =>
            page.Keys.Select(pageKey => KeyOf(pageKey.Key))
                .Concat(
                    (page.Tab?.Sections ?? []).SelectMany(section =>
                        section.Keys.Select(tabKey => KeyOf(tabKey.Key))
                    )
                )
        );

    private static IEnumerable<MusicKey?> SourceKeys(RunSource source) =>
        [KeyOf(source.StatesKey), KeyOf(source.States)];

    /// <summary>A key in any usual spelling, a mode collapsed to its major or minor as the ledger does.</summary>
    internal static MusicKey? KeyOf(string? text) =>
        MusicKey.FromString(text)
        ?? MusicKey.FromString(
            LedgerVocabulary.NormalizeKey(text) ?? LedgerVocabulary.CollapseModalStatement(text)
        );

    private static JsonObject? Parse(string? json)
    {
        try
        {
            return json is { Length: > 0 } ? JsonNode.Parse(json) as JsonObject : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
