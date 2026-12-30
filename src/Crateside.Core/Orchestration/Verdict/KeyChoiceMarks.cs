using Crateside.Core.Pairing;
using Humanizer;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>How two keys sit: the notes they share, and where they are on the Camelot wheel (ADR 0127).</summary>
public sealed record KeyDistance(MusicKey From, MusicKey To)
{
    public int SharedNotes => KeyRelations.Notes(From).Intersect(KeyRelations.Notes(To)).Count();

    /// <summary>All seven notes in common under different tonics: relative keys.</summary>
    public bool SameNotes =>
        SharedNotes is KeyRelations.ScaleNotes && From.Chromatic != To.Chromatic;

    /// <summary>One note apart.</summary>
    public bool Neighbours => SharedNotes is KeyRelations.ScaleNotes - 1;

    /// <summary>Adjacent on the wheel: the same letter, one number away.</summary>
    public bool CamelotAdjacent =>
        From.Mode == To.Mode && Math.Abs(From.CirclePos - To.CirclePos) is 1 or 11;
}

/// <summary>The choice the evidence leans to, and what leans.</summary>
public sealed record KeyLean(MusicKey Key, IReadOnlyList<string> Because);

/// <summary>Keys that share all their notes, together.</summary>
public sealed record SameNotesGroup(IReadOnlyList<MusicKey> Keys);

/// <summary>The shape of the choices: how many ways they split, and whether the ways are neighbours.</summary>
public sealed record KeySplit(IReadOnlyList<SameNotesGroup> Groups, bool AllNeighbours)
{
    public string Text =>
        Groups.Count switch
        {
            0 => string.Empty,
            1 when Groups[0].Keys.Count < 2 => string.Empty,
            1 => $"These name the same notes: {KeyChoiceMarks.Join(Groups[0])}.",
            var ways =>
                $"These split {ways.ToWords()} ways: {string.Join(" against ", Groups.Select(KeyChoiceMarks.Join))}"
                    + (AllNeighbours ? ", and they are neighbours." : "."),
        };
}

/// <summary>One row of the picker: the choice, what its button names, whether the evidence leans to it, and what is said of it.</summary>
public sealed record KeyRow(KeyChoice Choice, string Name, KeyLean? Lean, string? Note)
{
    /// <summary>Who named it; the leaning row lists the judge too.</summary>
    public IReadOnlyList<string> NamedBy => Lean?.Because ?? Choice.NamedBy;
}

/// <summary>The picker's rows in the order shown, and the line above them; empty where there is nothing to say (ADR 0127).</summary>
public sealed record KeyPickerMarks(IReadOnlyList<KeyRow> Rows, string Split)
{
    public static KeyPickerMarks Of(IReadOnlyList<KeyChoice> choices, MusicKey? judged = null)
    {
        var lean = KeyChoiceMarks.Lean(choices, judged);
        var ordered = choices
            .OrderBy(choice =>
                lean is null ? 2
                : Leans(choice, lean) ? 0
                : choice.Key == lean.Key || new KeyDistance(lean.Key, choice.Key).SameNotes ? 1
                : 2
            )
            .ToList();
        var split = KeyChoiceMarks.Split(ordered.Select(choice => choice.Key)).Text;

        if (judged is not null && !choices.Any(choice => Leans(choice, lean!)))
            split =
                $"The judge named {KeyChoiceMarks.Say(judged)}, which no detector or page names: it is under Any key. {split}".TrimEnd();

        return new(
            [
                .. ordered.Select(choice => new KeyRow(
                    choice,
                    KeyChoiceMarks.Name(choice),
                    lean is not null && choices.Count > 1 && Leans(choice, lean) ? lean : null,
                    NoteOf(choice, lean)
                )),
            ],
            split
        );
    }

    private static bool Leans(KeyChoice choice, KeyLean lean) =>
        choice.Key == lean.Key && choice.Mode is null;

    private static string? NoteOf(KeyChoice choice, KeyLean? lean) =>
        lean is null || Leans(choice, lean) ? null
        : choice.Mode is not null && choice.Key == lean.Key
            ? $"Tagged as {KeyChoiceMarks.Say(choice.Key)}."
        : KeyChoiceMarks.Describe(choice.Key, lean.Key);
}

/// <summary>What the key picker marks beside its choices, as pure functions of the readings (ADR 0127).</summary>
public static class KeyChoiceMarks
{
    private static readonly int[] FlatMajors = [1, 3, 8, 10];
    private static readonly int[] FlatMinors = [3, 10];

    /// <summary>The key as the screen spells it: <c>B♭ major</c>, <c>G minor</c>.</summary>
    public static string Say(MusicKey key)
    {
        var flat =
            key.Mode is Mode.Major
                ? FlatMajors.Contains(key.Chromatic)
                : FlatMinors.Contains(key.Chromatic);
        var tonic = (flat ? key.FlatName : key.SharpName).Split(' ')[0];

        return $"{tonic} {key.Mode.ToString().ToLowerInvariant()}";
    }

    /// <summary>A choice as its button names it: <c>G minor</c>, <c>D Dorian</c>.</summary>
    public static string Name(KeyChoice choice) =>
        choice.Mode is { } mode ? $"{Say(choice.Key).Split(' ')[0]} {mode}" : Say(choice.Key);

    public static KeyDistance Between(MusicKey from, MusicKey to) => new(from, to);

    /// <summary>The choices grouped by the notes they share: relative keys together, in the order first met.</summary>
    public static IReadOnlyList<SameNotesGroup> SameNotes(IEnumerable<MusicKey> keys)
    {
        List<List<MusicKey>> groups = [];

        foreach (var key in keys.Distinct())
        {
            if (groups.FirstOrDefault(group => new KeyDistance(group[0], key).SameNotes) is { } own)
                own.Add(key);
            else
                groups.Add([key]);
        }

        return [.. groups.Select(group => new SameNotesGroup(group))];
    }

    /// <summary>
    /// The choice the evidence leans to: the judge's key when it named one, else the most-named
    /// choice. A tie for the most gives none.
    /// </summary>
    public static KeyLean? Lean(IReadOnlyList<KeyChoice> choices, MusicKey? judged = null)
    {
        if (judged is not null)
        {
            var named = choices.FirstOrDefault(choice =>
                choice.Key == judged && choice.Mode is null
            );

            return new KeyLean(
                judged,
                ["judge", .. named?.NamedBy.Where(by => by is not "judge") ?? []]
            );
        }

        var most = choices.Select(choice => choice.NamedBy.Count).DefaultIfEmpty(0).Max();
        var leading = choices.Where(choice => choice.NamedBy.Count == most).ToList();

        return most > 0 && leading is [var only] ? new KeyLean(only.Key, only.NamedBy) : null;
    }

    /// <summary>The shape of the split among the choices.</summary>
    public static KeySplit Split(IEnumerable<MusicKey> keys)
    {
        var groups = SameNotes(keys);
        var neighbours =
            groups.Count > 1
            && groups
                .SelectMany(
                    (first, index) => groups.Skip(index + 1).Select(second => (first, second))
                )
                .All(pair =>
                    pair.first.Keys.Any(a =>
                        pair.second.Keys.Any(b => new KeyDistance(a, b).Neighbours)
                    )
                );

        return new KeySplit(groups, neighbours);
    }

    /// <summary>What to say of <paramref name="choice"/> against <paramref name="anchor"/>; null for the anchor itself.</summary>
    public static string? Describe(MusicKey choice, MusicKey anchor)
    {
        if (choice == anchor)
            return null;

        var distance = new KeyDistance(anchor, choice);
        var codes = $"{choice.CamelotCode}/{anchor.CamelotCode}";

        return distance switch
        {
            { SameNotes: true } =>
                $"{Say(anchor)} = {Say(choice)}, same notes ({anchor.CamelotCode}/{choice.CamelotCode})",
            { Neighbours: true } =>
                $"{Say(choice)}: {(distance.CamelotAdjacent ? "a Camelot neighbour" : "a neighbour")} of {Say(anchor)} ({codes}), shares {distance.SharedNotes} of {KeyRelations.ScaleNotes} notes. Pairings will mostly work either way.",
            _ =>
                $"{Say(choice)}: shares {distance.SharedNotes} of {KeyRelations.ScaleNotes} notes with {Say(anchor)} ({codes}).",
        };
    }

    internal static string Join(SameNotesGroup group) => string.Join(" / ", group.Keys.Select(Say));
}
