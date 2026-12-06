using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Lrclib;

/// <summary>One track LRCLIB is still to be asked about, and separation waits on (ADR 0117).</summary>
public sealed record LrclibAsk(string TrackKey, string Artist, string Title, string SourcePath);

/// <summary>Which tracks are owed an LRCLIB ask: what the worker asks and the separation selector waits on.</summary>
public sealed class LrclibAsks(LrclibStore store, WorkingSet workingSet)
{
    /// <summary>
    /// Every unseparated track the person has said nothing about the plan of, with a judged name
    /// and its audio held, that LRCLIB has neither answered nor failed three times on.
    /// </summary>
    public IReadOnlyList<LrclibAsk> Owed(
        IEnumerable<WorkItem> unseparated,
        IReadOnlyDictionary<string, TrackInstruction> instructions,
        KeyLedger ledger
    )
    {
        var asked = store.Read();

        return
        [
            .. unseparated
                .DistinctBy(item => item.TrackKey, StringComparer.Ordinal)
                .Where(item =>
                    !item.IsUnavailable
                    && instructions.GetValueOrDefault(item.TrackKey) is not { Plan: not null }
                    && asked.GetValueOrDefault(item.TrackKey) is not { IsSettled: true }
                )
                .Select(item =>
                    ledger.TryGetLatestByTrackKey(item.TrackKey, out var run)
                    && run is { Artist: { Length: > 0 } artist, Title: { Length: > 0 } title }
                    && workingSet.TryGetSource(item.TrackKey, out var source)
                        ? new LrclibAsk(item.TrackKey, artist, title, source)
                        : null
                )
                .OfType<LrclibAsk>(),
        ];
    }
}
