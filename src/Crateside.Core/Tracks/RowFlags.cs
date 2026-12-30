using System.Globalization;
using Crateside.Core.Loudness;
using Crateside.Core.Tempo;
using Humanizer;

namespace Crateside.Core.Tracks;

public enum FlagTone
{
    Alert,
    Auto,
    Neutral,

    /// <summary>A question waiting for the user.</summary>
    Ask,
}

/// <param name="Spread">Set in mono after the words, where the tempo flag has one.</param>
/// <param name="Count">Set in mono before the words: the tempo chip's number of tempos.</param>
/// <param name="Explained">Its explanation is drawn elsewhere with its own action, so the notes list leaves it out.</param>
/// <param name="Hover">What the chip says on hover, and beside it in the full list.</param>
public sealed record RowFlag(
    string Words,
    FlagTone Tone,
    string? Hover = null,
    string? Spread = null,
    bool Explained = false,
    int? Count = null
)
{
    public string Text =>
        string.Join(
            ' ',
            new[] { Count?.ToString(CultureInfo.InvariantCulture), Words, Spread }.OfType<string>()
        );

    public string Described => Hover is null ? Text : $"{Text}: {Hover}";
}

/// <summary>The flags a Tracks row carries, most urgent first: red ones, then Auto warp, then the tempo's.</summary>
public static class RowFlags
{
    public const string ListedInstrumentalHover =
        "LRCLIB lists it as instrumental, so it starts on the Instrumental recipe: the source and a drum guide.";

    public static IReadOnlyList<RowFlag> Of(TrackRow row) =>
        [.. Alerts(row), .. LrclibFlags(row), .. AutoWarpFlag(row), .. TempoFlag(row)];

    /// <summary>The flags the notes list on Track details spells out: every one whose explanation is not drawn elsewhere.</summary>
    public static IReadOnlyList<RowFlag> Notes(TrackRow row) =>
        [.. Of(row).Where(flag => !flag.Explained)];

    public static bool AnyIn(IEnumerable<TrackRow> rows) => rows.Any(row => Of(row).Count > 0);

    /// <summary>The <c>+N</c> chip's hover: every flag after the first, one per line.</summary>
    public static string Rest(IReadOnlyList<RowFlag> flags) =>
        string.Join('\n', flags.Skip(1).Select(flag => flag.Described));

    private static IEnumerable<RowFlag> Alerts(TrackRow row)
    {
        if (row.AuditNote is not null)
            yield return new RowFlag(
                "stale key tags",
                FlagTone.Alert,
                "Ableton's key on these files is not the current verdict."
            );

        if (row.AwaitingRename > 0)
            yield return new RowFlag(
                $"{"file".ToQuantity(row.AwaitingRename)} not renamed",
                FlagTone.Alert
            );

        if (row.RefusedSources.Count > 0)
            yield return new RowFlag(
                "source: your call",
                FlagTone.Ask,
                "An added source's upload has no Premium audio. Add it anyway, or don't, under its line."
            );

        if (row.HasNearSilentVocal)
            yield return new RowFlag(
                "vocals near-silent",
                FlagTone.Alert,
                $"The vocal stem is more than {NearSilentVocal.ThresholdDb} dB quieter than the instrumental, so there may be nothing to separate.",
                Explained: true
            );
    }

    /// <summary>What LRCLIB has to do with the track's plan (ADR 0117).</summary>
    private static IEnumerable<RowFlag> LrclibFlags(TrackRow row)
    {
        if (row.ListedInstrumental)
            yield return new RowFlag(
                "LRCLIB: instrumental",
                FlagTone.Neutral,
                ListedInstrumentalHover,
                Explained: true
            );

        if (row.AwaitingLrclib)
            yield return new RowFlag(
                "asking LRCLIB",
                FlagTone.Neutral,
                "Separation waits while LRCLIB is asked whether this is an instrumental: at most three tries."
            );
    }

    private static IEnumerable<RowFlag> AutoWarpFlag(TrackRow row)
    {
        if (row.AutoWarp)
            yield return new RowFlag(
                "Auto warp",
                FlagTone.Auto,
                "A stem's warp is crateside's guess at the tempo, not one you saved."
            );
    }

    private static IEnumerable<RowFlag> TempoFlag(TrackRow row)
    {
        if (row.Bpm is not { } tempo)
            yield break;

        var figure = TempoFormat.Format(tempo);

        if (figure.Flag is { } flag)
            yield return new RowFlag(
                flag.Words,
                FlagTone.Neutral,
                flag.Hover,
                flag.Spread,
                Count: flag.Count
            );
    }
}
