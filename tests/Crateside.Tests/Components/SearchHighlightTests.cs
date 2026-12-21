namespace Crateside.Tests.Components;

public sealed class SearchHighlightTests
{
    private static string Css() =>
        File.ReadAllText(
            Path.Combine(
                Repository.Root(),
                "src",
                "Crateside",
                "Components",
                "TrackSearchBox.razor.css"
            )
        );

    [Fact]
    public void The_keyboard_selected_result_is_lighter_than_the_list_and_has_a_second_cue_that_hover_shares()
    {
        var css = Css();
        var start = css.IndexOf(".results li.highlight:not(.heading)", StringComparison.Ordinal);
        Assert.True(start >= 0);

        var rule = css[start..(css.IndexOf('}', start) + 1)];

        // Hover and the arrow keys look the same.
        Assert.Contains(":hover", rule);
        // Lighter than the list (--raised), not darker (--surface), and marked by more than its tone.
        Assert.Contains("rgba(255, 255, 255", rule);
        Assert.DoesNotContain("var(--surface)", rule);
        Assert.Contains("box-shadow: inset 3px 0 0 var(--accent)", rule);
    }
}
