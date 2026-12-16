using System.Text;

namespace Crateside.Core.Ledger;

/// <summary>The verdicts the calculation puts below the tag line, as the one-off list the maintainer answers (ADR 0119).</summary>
public static class BasisReviewList
{
    public static IReadOnlyList<LedgerRun> Held(KeyLedger ledger) =>
        [
            .. ledger
                .Latest.Where(run => run.Basis is { HeldForReview: true })
                .OrderBy(run => run.Artist, StringComparer.OrdinalIgnoreCase)
                .ThenBy(run => run.Title, StringComparer.OrdinalIgnoreCase),
        ];

    public static string Markdown(IReadOnlyList<LedgerRun> held)
    {
        var text = new StringBuilder();

        text.AppendLine("# The verdicts that drop below the tag line").AppendLine();
        text.AppendLine(
            "Each row is a verdict tagged today (HIGH or MEDIUM) that the calculation of ADR 0119 puts at "
                + "LOW. Until you have seen this list they stay tagged; after it the calculation acts on its own."
        );
        text.AppendLine()
            .AppendLine(
                "**Your call**: write the key you hear, \"ok\" to let it park, or \"keep\" to keep today's key tagged. "
                    + "**Row** is the calculation row that gave LOW (6: one silver page alone; 8: a page states another "
                    + "key; 11: keydetect and one backer with madmom dissenting at 0.80 or more, or keydetect not firm "
                    + "(its 1.9.0 key-profile and third counts short of the maximum, or r below 0.80 on older evidence); 12: madmom and Essentia against keydetect; 13: one detector or none)."
            );
        text.AppendLine().AppendLine($"{held.Count} verdicts.").AppendLine();
        text.AppendLine("| track | videoId | today | row | basis | your call |");
        text.AppendLine("|---|---|---|---|---|---|");

        foreach (var run in held)
            text.AppendLine(
                $"| {Cell(run.Artist)} – {Cell(run.Title)} | `{run.SourceTrackKey}` | {run.Key}, "
                    + $"{run.RecordedConfidence.ToString().ToLowerInvariant()} | {run.Basis!.Row} | "
                    + $"{Cell(run.Basis.Line)}{Unread(run.Basis)} | |"
            );

        return text.ToString();
    }

    private static string Unread(VerdictBasis basis) =>
        basis
            .Readings.Where(reading => reading.Stance is DetectorStance.Unread)
            .Select(reading => reading.Name)
            .ToList()
            is { Count: > 0 } unread
            ? $"; unread: {string.Join(", ", unread)}"
            : string.Empty;

    private static string Cell(string? text) =>
        (text ?? string.Empty).Replace("|", "\\|", StringComparison.Ordinal);
}
