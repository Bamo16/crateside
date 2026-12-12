using Crateside.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.MusicBrainz;

public enum ReleaseFillOutcome
{
    Filled,
    NoMatch,
    NoAnswer,
}

/// <summary>What MusicBrainz said of a track's release, kept beside what its source said (ADR 0118).</summary>
public sealed record ReleaseFill(
    string TrackKey,
    ReleaseFillOutcome Outcome,
    DateTimeOffset AskedAt,
    int Attempts,
    string? RecordingId = null,
    string? ReleaseId = null,
    int? Year = null,
    string? Label = null,
    string? ReleaseType = null,
    string? CoverFile = null
)
{
    /// <summary>How many unanswered asks a track gets before it is left alone.</summary>
    public const int MaxAttempts = 3;

    /// <summary>Answered, or out of tries: nothing more is asked.</summary>
    public bool IsSettled => Outcome is not ReleaseFillOutcome.NoAnswer || Attempts >= MaxAttempts;
}

/// <summary>MusicBrainz's answers about releases, kept in the ledger by track key (ADR 0118).</summary>
public sealed class ReleaseFillStore(LedgerStore ledger)
{
    private readonly Lock _gate = new();

    private Dictionary<string, ReleaseFill>? _cached;

    public IReadOnlyDictionary<string, ReleaseFill> Read()
    {
        lock (_gate)
            return new Dictionary<string, ReleaseFill>(_cached ??= Load(), StringComparer.Ordinal);
    }

    public ReleaseFill? Of(string trackKey)
    {
        lock (_gate)
            return (_cached ??= Load()).GetValueOrDefault(trackKey);
    }

    /// <summary>Keeps an answer, counting it as one more try.</summary>
    public ReleaseFill Record(ReleaseFill answer)
    {
        lock (_gate)
        {
            var fills = _cached ??= Load();
            var fill = answer with
            {
                Attempts = (fills.GetValueOrDefault(answer.TrackKey)?.Attempts ?? 0) + 1,
            };

            fills[fill.TrackKey] = fill;
            ledger.Save(context =>
                context.Upsert(
                    context.ReleaseFills,
                    row => row.TrackKey == fill.TrackKey,
                    new ReleaseFillRow
                    {
                        TrackKey = fill.TrackKey,
                        Outcome = fill.Outcome,
                        AskedAt = fill.AskedAt,
                        Attempts = fill.Attempts,
                        RecordingId = fill.RecordingId,
                        ReleaseId = fill.ReleaseId,
                        Year = fill.Year,
                        Label = fill.Label,
                        ReleaseType = fill.ReleaseType,
                        CoverFile = fill.CoverFile,
                    }
                )
            );

            return fill;
        }
    }

    /// <summary>Drops the answer, so the track is asked again (a source swap).</summary>
    public void Forget(string trackKey)
    {
        lock (_gate)
        {
            if (!(_cached ??= Load()).Remove(trackKey))
                return;

            ledger.Save(context =>
                context.ReleaseFills.RemoveRange(
                    context.ReleaseFills.Where(row => row.TrackKey == trackKey)
                )
            );
        }
    }

    private Dictionary<string, ReleaseFill> Load() =>
        ledger
            .Query(context => context.ReleaseFills.AsNoTracking().ToList())
            .ToDictionary(
                row => row.TrackKey,
                row => new ReleaseFill(
                    row.TrackKey,
                    row.Outcome,
                    row.AskedAt,
                    row.Attempts,
                    row.RecordingId,
                    row.ReleaseId,
                    row.Year,
                    row.Label,
                    row.ReleaseType,
                    row.CoverFile
                ),
                StringComparer.Ordinal
            );
}
