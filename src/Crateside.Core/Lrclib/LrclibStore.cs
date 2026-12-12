using Crateside.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Lrclib;

/// <summary>What LRCLIB last said of a track, how often it was asked, and whether its answer set the plan.</summary>
public sealed record LrclibRecord(
    string TrackKey,
    LrclibAnswer Answer,
    DateTimeOffset AskedAt,
    int Attempts,
    bool ChangedPlan
)
{
    /// <summary>How many unanswered asks a track waits through before it is separated anyway (ADR 0117).</summary>
    public const int MaxAttempts = 3;

    /// <summary>Answered, or out of tries: nothing more will be asked, and nothing waits on it.</summary>
    public bool IsSettled => Answer is not LrclibAnswer.NoAnswer || Attempts >= MaxAttempts;
}

/// <summary>LRCLIB's answers, kept in the ledger by track key (#184, ADR 0117).</summary>
public sealed class LrclibStore(LedgerStore ledger)
{
    private readonly Lock _gate = new();

    private Dictionary<string, LrclibRecord>? _cached;

    public IReadOnlyDictionary<string, LrclibRecord> Read()
    {
        lock (_gate)
            return new Dictionary<string, LrclibRecord>(_cached ??= Load(), StringComparer.Ordinal);
    }

    /// <summary>Keeps an answer, counting it as one more try.</summary>
    public LrclibRecord Record(
        string trackKey,
        LrclibAnswer answer,
        DateTimeOffset at,
        bool changedPlan = false
    )
    {
        lock (_gate)
        {
            var records = _cached ??= Load();
            var record = new LrclibRecord(
                trackKey,
                answer,
                at,
                (records.GetValueOrDefault(trackKey)?.Attempts ?? 0) + 1,
                changedPlan
            );

            records[trackKey] = record;
            ledger.Save(context =>
                context.Upsert(
                    context.LrclibAnswers,
                    row => row.TrackKey == trackKey,
                    new LrclibAnswerRow
                    {
                        TrackKey = trackKey,
                        Answer = answer,
                        AskedAt = at,
                        Attempts = record.Attempts,
                        ChangedPlan = changedPlan,
                    }
                )
            );

            return record;
        }
    }

    private Dictionary<string, LrclibRecord> Load() =>
        ledger
            .Query(context => context.LrclibAnswers.AsNoTracking().ToList())
            .ToDictionary(
                row => row.TrackKey,
                row => new LrclibRecord(
                    row.TrackKey,
                    row.Answer,
                    row.AskedAt,
                    row.Attempts,
                    row.ChangedPlan
                ),
                StringComparer.Ordinal
            );
}
