using Crateside.Core.Imports;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Lrclib;

/// <summary>
/// Asks LRCLIB about one owed track and keeps the answer; an instrumental with no plan said starts
/// on the Instrumental recipe (ADR 0077, 0117).
/// </summary>
public sealed class LrclibAsker(
    LrclibLookup lookup,
    LrclibStore store,
    TrackInstructionStore instructions,
    TimeProvider time
)
{
    /// <summary>Asks, unless an earlier ask has settled it since the scan that listed it.</summary>
    public async Task<LrclibRecord> AskAsync(LrclibAsk ask, CancellationToken ct = default)
    {
        if (store.Read().GetValueOrDefault(ask.TrackKey) is { IsSettled: true } settled)
            return settled;

        var answer = DurationOf(ask.SourcePath) is > 0 and var seconds
            ? await lookup.AskAsync(ask.Artist, ask.Title, seconds, ct)
            : LrclibAnswer.NoAnswer;

        return Apply(ask.TrackKey, answer);
    }

    /// <summary>Keeps the answer, and sets the Instrumental plan only where the plan is still unsaid.</summary>
    public LrclibRecord Apply(string trackKey, LrclibAnswer answer)
    {
        // Read again: the person may have chosen a plan while LRCLIB was being asked.
        var changes =
            answer is LrclibAnswer.Instrumental
            && instructions
                .Read()
                .FirstOrDefault(track => track.TrackKey.Equals(trackKey, StringComparison.Ordinal))
                is not { Plan: not null };

        if (changes)
            instructions.SetPlan(trackKey, Recipes.PlanOf(Recipe.Instrumental));

        return store.Record(trackKey, answer, time.GetUtcNow(), changes);
    }

    /// <summary>The source's length in seconds, or 0 when it cannot be read.</summary>
    private static double DurationOf(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);

            return file.Properties.Duration.TotalSeconds;
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or TagLib.CorruptFileException
                        or TagLib.UnsupportedFormatException
            )
        {
            return 0;
        }
    }
}
