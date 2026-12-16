using System.Text.RegularExpressions;

namespace Crateside.Tests.Components;

/// <summary>The Tracks table's fixed columns, read from its stylesheet, have to fit the narrowest window.</summary>
public sealed partial class TracksTableWidthTests
{
    private const double RowPadding = 44;

    [Theory]
    [InlineData(760)]
    [InlineData(1000)]
    [InlineData(1599)]
    public void The_row_with_a_notes_column_leaves_no_horizontal_scroll(int width)
    {
        var css = Rules(
            File.ReadAllText(
                Path.Combine(
                    Repository.Root(),
                    "src",
                    "Crateside",
                    "Components",
                    "Pages",
                    "Tracks.razor.css"
                )
            ),
            width
        );

        var notes = css.Last(rule => rule.Selector == ".heads.notes,.row.notes").Value[
            "--notes-column"
        ];
        var columns = css.Last(rule =>
            rule.Selector == ".heads,.row" && rule.Value.ContainsKey("grid-template-columns")
        ).Value["grid-template-columns"];
        var gap = double.Parse(
            css.Last(rule => rule.Selector == ".heads,.row" && rule.Value.ContainsKey("gap"))
                .Value["gap"]
                .Replace("px", ""),
            System.Globalization.CultureInfo.InvariantCulture
        );

        var tracks = columns
            .Replace("var(--notes-column)", notes)
            .Replace("var(--wide-columns)", width >= 1600 ? "100px 90px" : "")
            .Replace("var(--since-column)", "")
            .Replace("minmax(0,1fr)", "0px")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var fixedWidth = tracks.Sum(track =>
            double.Parse(track.Replace("px", ""), System.Globalization.CultureInfo.InvariantCulture)
        );

        Assert.True(
            fixedWidth + (tracks.Length - 1) * gap + RowPadding <= width,
            $"{tracks.Length} columns need {fixedWidth + (tracks.Length - 1) * gap + RowPadding}px at {width}px"
        );
    }

    private sealed record Rule(string Selector, Dictionary<string, string> Value);

    /// <summary>The top-level and <c>@media</c> rules that apply at a width, in source order.</summary>
    private static List<Rule> Rules(string css, int width)
    {
        css = CommentPattern().Replace(css, "");
        List<Rule> rules = [];
        var at = 0;

        while (at < css.Length)
        {
            var open = css.IndexOf('{', at);

            if (open < 0)
                break;

            var head = css[at..open].Trim();
            var close = Closing(css, open);
            var body = css[(open + 1)..close];

            if (head.StartsWith("@media"))
            {
                if (Applies(head, width))
                    rules.AddRange(Rules(body, width));
            }
            else if (!head.StartsWith('@'))
            {
                rules.Add(new(Regex.Replace(head, @"\s+", ""), Declarations(body)));
            }

            at = close + 1;
        }

        return rules;
    }

    private static bool Applies(string media, int width) =>
        MediaPattern()
            .Matches(media)
            .All(condition =>
                double.Parse(
                    condition.Groups[2].Value,
                    System.Globalization.CultureInfo.InvariantCulture
                )
                    is var limit
                && (condition.Groups[1].Value == "max" ? width <= limit : width >= limit)
            ) && !media.Contains("prefers-");

    private static int Closing(string css, int open)
    {
        var depth = 0;

        for (var i = open; i < css.Length; i++)
        {
            depth += css[i] switch
            {
                '{' => 1,
                '}' => -1,
                _ => 0,
            };

            if (depth == 0)
                return i;
        }

        return css.Length - 1;
    }

    private static Dictionary<string, string> Declarations(string body) =>
        body.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(':', 2))
            .Where(pair => pair.Length == 2)
            .ToDictionary(
                pair => pair[0].Trim(),
                pair =>
                    Regex
                        .Replace(pair[1].Trim(), @"\s*,\s*", ",")
                        .Replace("\r", "")
                        .Replace("\n", " ")
                        is var value
                        ? Regex.Replace(value, @"\s+", " ").Replace("(0, 1fr)", "(0,1fr)")
                        : value,
                StringComparer.Ordinal
            );

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"\((max|min)-width:\s*([\d.]+)px\)")]
    private static partial Regex MediaPattern();
}
