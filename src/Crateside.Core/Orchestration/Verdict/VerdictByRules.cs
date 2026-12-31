using System.Globalization;
using Crateside.Core.Ledger;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>Records a ruling for a track whose evidence and pages settle its key, before any judge is asked (ADR 0076).</summary>
public sealed class VerdictByRules(
    LedgerStore store,
    WorkingSet workingSet,
    SourceIndex sources,
    PageLookups lookups,
    TimeProvider time,
    TrackInstructionStore? instructions = null,
    TracksService? tracks = null
)
{
    /// <summary>The recorded ruling, or null when the rules leave the track open.</summary>
    public async Task<VerdictResult?> TryRuleAsync(WorkOrder order, CancellationToken ct = default)
    {
        if (!workingSet.TryReadEvidence(order.TrackKey, out var evidence))
            return null;

        var found = await lookups.LookUpAsync(order, ct);

        if (
            lookups.NamesOf(order) is not var (artist, title)
            || !VerdictRules.TryRule(
                evidence,
                lookups.Effective(order.TrackKey, found),
                out var ruling
            )
        )
            return null;

        var audio = sources.PathFor(order);
        var held = lookups.HeldRun(order);

        if (
            store.Record(
                new RunRecord
                {
                    RecordedAt = time.GetUtcNow(),
                    Song = held?.Song ?? LedgerVocabulary.SongIdentity(artist, title),
                    Artist = artist,
                    Title = LedgerVocabulary.WithoutStemSuffix(title),
                    SourceUrl = order.SourceUrl,
                    InputPath = audio,
                    InputKind = audio is null ? null : "full_mix",
                    Confidence = ruling.Confidence,
                    DecidedBy = DecidedBy.Rules,
                    Center = ruling.Center,
                    Sources = ruling.Sources,
                    Candidates = ruling.Candidates,
                    Reasoning = ruling.Reasoning,
                    Evidence = LateReading.Unstamped(evidence),
                    Lookups = VerdictRecording.Serialized(found),
                }
            )
            is RecordOutcome.Refused(var field, var problem)
        )
            return VerdictResult.Failed($"the ledger refused the ruling: {field}: {problem}");

        VerdictRecording.LinkSwappedSource(store, order);

        return VerdictResult.Succeeded(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{ruling.Center.Name}, {ruling.Confidence.ToString().ToUpperInvariant()}, ruled by crateside"
            )
        );
    }

    /// <summary>Rules again on a rule-decided song's latest evidence, as a new run; null when its latest verdict is not the rules' (ADR 0108).</summary>
    public RuledAgain? RuleAgain(string song)
    {
        if (
            store.LatestRecord(song)
                is not {
                    DecidedBy: DecidedBy.Rules,
                    Center: { } before,
                    Evidence: { } evidence
                } run
            || !store.Read().TryGetLatestBySong(song, out var latest)
            || latest.SourceTrackKey is not { } upload
        )
            return null;

        // The run names the upload it read; the track, its page choices and its Activity are under the track's own key.
        // An upload that is also a track of its own stays its own.
        var trackKey = tracks?.Keys.Contains(upload) is true
            ? upload
            : instructions?.SwappedTo().GetValueOrDefault(upload) ?? upload;

        if (
            !VerdictRules.TryRule(
                evidence,
                lookups.Effective(trackKey, RunEvidence.ReadLookups(run.Lookups)),
                out var ruling
            )
        )
            return new RuledAgain(
                trackKey,
                true,
                $"the rules no longer settle it on the new detector build; {before.Name} stands"
            );

        if (
            store.Record(
                run with
                {
                    RecordedAt = time.GetUtcNow(),
                    Confidence = ruling.Confidence,
                    Center = ruling.Center,
                    Sources = ruling.Sources,
                    Candidates = ruling.Candidates,
                    Reasoning = ruling.Reasoning,
                    Evidence = LateReading.Unstamped(evidence),
                }
            )
            is RecordOutcome.Refused(var field, var problem)
        )
            return new RuledAgain(
                trackKey,
                false,
                $"the ledger refused the ruling made again: {field}: {problem}"
            );

        return new RuledAgain(
            trackKey,
            true,
            ruling.Center == before
                ? $"ruled again on the new detector build: {before.Name}, unchanged"
                : $"ruled again on the new detector build: {before.Name} → {ruling.Center.Name}"
        );
    }
}

/// <summary>What ruling again on new evidence did, in one line for the track's Activity.</summary>
public sealed record RuledAgain(string TrackKey, bool IsSuccess, string Summary);
