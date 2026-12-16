using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;

namespace Crateside.Tests.Orchestration.Verdict;

/// <summary>What the key picker marks beside its choices, on Seven Lions, OAKS - Summer (tqeWraoXsd0) (ADR 0127).</summary>
public sealed class KeyChoiceMarksTests
{
    private static MusicKey Key(string name) => MusicKey.FromString(name)!;

    private static readonly MusicKey GMinor = Key("G minor");
    private static readonly MusicKey BFlatMajor = Key("A# major");
    private static readonly MusicKey CMinor = Key("C minor");

    /// <summary>The choices Summer's readings give: keydetect and the judge on G minor, madmom on A# major, Essentia and keydetect's runner-up on C minor.</summary>
    private static readonly KeyChoice[] Summer =
    [
        new(GMinor, ["keydetect", "judge"]),
        new(BFlatMajor, ["madmom"]),
        new(CMinor, ["Essentia", "keydetect's runner-up"]),
    ];

    [Fact]
    public void Relative_keys_share_all_seven_notes_and_are_joined()
    {
        Assert.True(MarksFor(GMinor, BFlatMajor).SameNotes);
        Assert.Equal(7, MarksFor(GMinor, BFlatMajor).SharedNotes);
        Assert.False(MarksFor(GMinor, CMinor).SameNotes);
        Assert.False(MarksFor(GMinor, GMinor).SameNotes);
        Assert.Equal(
            "G minor = B♭ major, same notes (6A/6B)",
            KeyChoiceMarks.Describe(BFlatMajor, GMinor)
        );
    }

    private static KeyDistance MarksFor(MusicKey from, MusicKey to) =>
        KeyChoiceMarks.Between(from, to);

    [Fact]
    public void The_lean_is_the_judges_key_when_a_judge_named_one()
    {
        var lean = KeyChoiceMarks.Lean(Summer, judged: GMinor);

        Assert.Equal(GMinor, lean!.Key);
        Assert.Equal(["judge", "keydetect"], lean.Because);
    }

    [Fact]
    public void With_no_judge_the_lean_is_the_most_named_choice()
    {
        KeyChoice[] choices =
        [
            new(GMinor, ["keydetect"]),
            new(BFlatMajor, ["madmom"]),
            new(CMinor, ["Essentia", "keydetect's runner-up"]),
        ];

        var lean = KeyChoiceMarks.Lean(choices);

        Assert.Equal(CMinor, lean!.Key);
        Assert.Equal(["Essentia", "keydetect's runner-up"], lean.Because);
    }

    [Fact]
    public void A_tie_for_the_most_named_gives_no_lean()
    {
        Assert.Null(KeyChoiceMarks.Lean(Summer));
        Assert.Null(KeyChoiceMarks.Lean([]));
    }

    [Fact]
    public void A_choice_one_note_away_is_a_Camelot_neighbour_and_pairings_mostly_work()
    {
        var distance = MarksFor(GMinor, CMinor);

        Assert.Equal(6, distance.SharedNotes);
        Assert.True(distance.Neighbours);
        Assert.True(distance.CamelotAdjacent);
        Assert.Equal(
            "C minor: a Camelot neighbour of G minor (5A/6A), shares 6 of 7 notes. Pairings will mostly work either way.",
            KeyChoiceMarks.Describe(CMinor, GMinor)
        );
    }

    [Fact]
    public void A_further_key_says_how_many_notes_it_shares_without_the_reassurance()
    {
        var text = KeyChoiceMarks.Describe(Key("D minor"), Key("C# minor"));

        Assert.Equal("D minor: shares 2 of 7 notes with C♯ minor (7A/12A).", text);
        Assert.Equal(
            "A minor: shares 5 of 7 notes with G minor (8A/6A).",
            KeyChoiceMarks.Describe(Key("A minor"), GMinor)
        );
    }

    [Fact]
    public void The_anchor_has_nothing_said_about_it() =>
        Assert.Null(KeyChoiceMarks.Describe(GMinor, GMinor));

    [Fact]
    public void Summers_choices_split_two_ways_and_the_ways_are_neighbours()
    {
        var split = KeyChoiceMarks.Split(Summer.Select(choice => choice.Key));

        Assert.Equal(2, split.Groups.Count);
        Assert.Equal([GMinor, BFlatMajor], split.Groups[0].Keys);
        Assert.Equal([CMinor], split.Groups[1].Keys);
        Assert.True(split.AllNeighbours);
        Assert.Equal(
            "These split two ways: G minor / B♭ major against C minor, and they are neighbours.",
            split.Text
        );
    }

    [Fact]
    public void Ways_that_are_not_neighbours_are_not_called_so()
    {
        var split = KeyChoiceMarks.Split([GMinor, Key("F# major")]);

        Assert.False(split.AllNeighbours);
        Assert.Equal("These split two ways: G minor against F♯ major.", split.Text);
    }

    [Fact]
    public void Choices_that_are_only_relatives_say_they_name_the_same_notes()
    {
        Assert.Equal(
            "These name the same notes: G minor / B♭ major.",
            KeyChoiceMarks.Split([GMinor, BFlatMajor]).Text
        );
        Assert.Equal(string.Empty, KeyChoiceMarks.Split([GMinor]).Text);
    }
}
