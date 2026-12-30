using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Crateside.Core.Tracks;

namespace Crateside.Api;

/// <summary>Records a call of the user's on a key, for the song page and the API alike (ADR 0127).</summary>
public sealed class KeyCalls(
    PersonsKey person,
    TracksService tracks,
    StageSignals signals,
    ActionLog actions
)
{
    public async Task<KeyCallOutcome> RecordAsync(
        TrackRow row,
        MusicKey key,
        DiatonicMode? mode,
        bool sure,
        string? by = null,
        CancellationToken ct = default
    )
    {
        var order = BarJudging.OrderFor(row);

        if (person.Choose(order, key, mode, sure) is RecordOutcome.Refused(var field, var why))
            return new KeyCallOutcome.Refused($"{field}: {why}");

        var name = mode is { } chosen
            ? KeyChoiceMarks.Name(new KeyChoice(key, [], chosen))
            : KeyChoiceMarks.Say(key);

        actions.Record(
            row.TrackKey,
            UserActionKind.KeyChosen,
            (
                mode is { } center
                    ? (MusicKey.CenterOf(key) with { Mode = center }).Name
                    : key.LedgerName
            ) + (sure ? string.Empty : ", not sure"),
            by: by
        );
        signals.Wake(JobStage.Handoff, JobStage.Tagging);
        await tracks.RefreshAsync(ct);

        var after = tracks.Current?.Rows.FirstOrDefault(held => held.TrackKey == row.TrackKey);

        return new KeyCallOutcome.Recorded(
            new KeyCallResult(
                name,
                sure,
                row.Verdict?.Confidence,
                after?.Confidence ?? KeyConfidence.Unknown,
                row.Samples.Count > 0
            )
        );
    }

    /// <summary>A new run on the key that stands, with only the sureness changed.</summary>
    public Task<KeyCallOutcome> SetSurenessAsync(
        TrackRow row,
        bool sure,
        string? by = null,
        CancellationToken ct = default
    )
    {
        if (person.CallOf(BarJudging.OrderFor(row)) is not { Center: { } center } held)
            return Refuse("there is no call of the user's on this track to change");

        if (held.NotSure != sure)
            return Refuse($"the call is already {(sure ? "sure" : "not sure")}");

        return MusicKey.FromString(center.Collapsed) is { } key
            ? RecordAsync(row, key, center.IsModal ? center.Mode : null, sure, by, ct)
            : Refuse($"{center.Collapsed} is not a key");
    }

    private static Task<KeyCallOutcome> Refuse(string why) =>
        Task.FromResult<KeyCallOutcome>(new KeyCallOutcome.Refused(why));
}

public abstract record KeyCallOutcome
{
    private KeyCallOutcome() { }

    public sealed record Recorded(KeyCallResult Result) : KeyCallOutcome;

    public sealed record Refused(string Why) : KeyCallOutcome;
}
