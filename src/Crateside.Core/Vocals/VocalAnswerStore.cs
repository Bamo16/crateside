using Crateside.Core.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.Vocals;

/// <summary>
/// The Lead or Sparse the person gave a vocal stem, kept in the ledger by stem identity: its track
/// and the preset that cut it, so a stem moved from staging into the library keeps its answer
/// (ADR 0087, 0090).
/// </summary>
public sealed class VocalAnswerStore(LedgerStore ledger)
{
    private readonly Lock _gate = new();

    private Dictionary<string, VocalAnswer>? _cached;

    /// <summary>Every answer, by stem identity.</summary>
    public IReadOnlyDictionary<string, string> Read()
    {
        lock (_gate)
            return (_cached ??= Load()).ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Value,
                StringComparer.Ordinal
            );
    }

    /// <summary>Every answer with where it was given, by stem identity (#193).</summary>
    public IReadOnlyDictionary<string, VocalAnswer> ReadAnswers()
    {
        lock (_gate)
            return new Dictionary<string, VocalAnswer>(_cached ??= Load(), StringComparer.Ordinal);
    }

    /// <param name="origin">Where the person gave it: the page, or Live.</param>
    public void Settle(string stem, string value, AnswerOrigin origin = AnswerOrigin.Page)
    {
        if (!VocalVocabulary.All.Contains(value))
            throw new ArgumentException($"'{value}' is not Lead or Sparse.", nameof(value));

        lock (_gate)
        {
            var answers = _cached ??= Load();

            answers[stem] = new VocalAnswer(value, origin);
            ledger.Save(context =>
                context.Upsert(
                    context.VocalAnswers,
                    row => row.Stem == stem,
                    new VocalAnswerRow
                    {
                        Stem = stem,
                        Answer = value,
                        Origin = AnswerOrigins.Name(origin),
                    }
                )
            );
        }
    }

    /// <summary>Takes the answer back, once the person has taken their tag off in Live or cleared it on the page.</summary>
    public void Clear(string stem)
    {
        lock (_gate)
        {
            var answers = _cached ??= Load();

            if (!answers.Remove(stem))
                return;

            ledger.Save(context =>
                context.VocalAnswers.RemoveRange(
                    context.VocalAnswers.Where(row => row.Stem == stem)
                )
            );
        }
    }

    private Dictionary<string, VocalAnswer> Load() =>
        ledger
            .Query(context => context.VocalAnswers.AsNoTracking().ToList())
            .ToDictionary(
                row => row.Stem,
                row => new VocalAnswer(row.Answer, AnswerOrigins.Parse(row.Origin)),
                StringComparer.Ordinal
            );
}

/// <summary>A stem's Lead or Sparse and where it was given; no origin is an answer kept before it was recorded, which reads as the person's call.</summary>
public sealed record VocalAnswer(string Value, AnswerOrigin? Origin);
