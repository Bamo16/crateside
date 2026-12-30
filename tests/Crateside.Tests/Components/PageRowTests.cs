using System.Net;
using Crateside.Components;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Tracks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace Crateside.Tests.Components;

public sealed class PageRowTests
{
    private const string Url = "https://www.hooktheory.com/theorytab/view/caramell/caramelldansen";

    private static readonly DateTimeOffset At = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private static readonly FetchedPage Looked = new()
    {
        Site = "Hooktheory",
        Url = Url,
        Heading = "Caramelldansen by Caramell",
        Keys = [new("Eb major", "Verse", 138)],
    };

    private static readonly ReadingSummary Newest = new(
        At,
        true,
        At.AddDays(-90),
        "eljest",
        [new("Eb major", "Intro", 138), new("Eb major", "Verse", 138)]
    );

    private static readonly ReadingSummary Older = new(
        At.AddDays(-200),
        false,
        null,
        null,
        [new("F# major", "Verse", 138)]
    );

    private static readonly PageChange Change = new(
        "3+ steps",
        [new("Intro", null, "Eb major"), new("Verse", "F# major", "Eb major")],
        At.AddDays(-90),
        "eljest"
    );

    [Fact]
    public async Task A_changed_page_says_what_changed_with_seen_and_its_readings()
    {
        var html = await RenderAsync(
            Row(PageRowState.Counted, Held(change: Change, history: [Older, Newest]))
        );

        Assert.Contains("Changed since the verdict", html);
        Assert.Contains("3+ steps", html);
        Assert.Matches(">none \u2192 <b[^>]*>Eb major</b>", html);
        Assert.Contains("eljest", html);
        Assert.Contains(">Seen</button>", html);
        Assert.Contains("Related recording…", html);
        Assert.Contains("Not this song", html);
        Assert.Contains("2 readings", html);
        Assert.Contains("no date", html);
        Assert.Contains("not given", html);
        Assert.DoesNotContain("before the shift", html);
    }

    [Fact]
    public async Task One_reading_draws_no_table_and_an_unchanged_page_no_notice()
    {
        var html = await RenderAsync(Row(PageRowState.Counted, Held(history: [Newest])));

        Assert.DoesNotContain("<details", html);
        Assert.DoesNotContain("Changed since the verdict", html);
    }

    [Fact]
    public async Task A_proposed_page_offers_confirm_this_recording_and_not_this_song()
    {
        var related = new PageRelation(RecordingRelation.Interpolation, 0, false);
        var html = await RenderAsync(Row(PageRowState.Proposed, Held(related)));

        Assert.Contains("Proposed by the judge · not counted", html);
        Assert.Contains("Interpolated here, no shift", html);
        Assert.Contains("Confirm…", html);
        Assert.Contains("This recording", html);
        Assert.Contains("Not this song", html);
    }

    [Fact]
    public async Task A_confirmed_page_shows_both_keys_and_is_taken_back_first()
    {
        var related = new PageRelation(RecordingRelation.SpeedUp, 3, true);
        var html = await RenderAsync(
            Row(PageRowState.Related, Held(related, history: [Older, Newest]))
        );

        Assert.Matches("Eb major \u2192 <b[^>]*>F# major</b>", html);
        Assert.Contains("Counted · sped up here, +3 semitones", html);
        Assert.Contains("Change…", html);
        Assert.Contains("Not related", html);
        Assert.DoesNotContain("Not this song", html);
        Assert.Contains("Keys as the page states them, before the shift.", html);
    }

    [Theory]
    [InlineData(PageRowState.Added, "Added by you · counted", "Undo")]
    [InlineData(PageRowState.Promoted, "Counted at your say", "Undo")]
    [InlineData(PageRowState.Candidate, "Unconfirmed · not counted", "Count this page")]
    [InlineData(PageRowState.Rejected, "Not this song · not counted", "Undo")]
    public async Task Every_other_state_reads_as_before(
        PageRowState state,
        string status,
        string action
    )
    {
        var html = await RenderAsync(Row(state, null));

        Assert.Contains(status, html);
        Assert.Contains($">{action}</button>", html);
        Assert.DoesNotContain("Related recording", html);
    }

    [Fact]
    public async Task A_shown_page_offers_nothing()
    {
        var html = await RenderAsync(Row(PageRowState.Shown, null));

        Assert.Contains("Shown, not counted", html);
        Assert.DoesNotContain("<button", html);
    }

    [Fact]
    public async Task With_several_pages_each_button_names_its_own()
    {
        var html = await RenderAsync(
            Row(PageRowState.Counted, Held(change: Change)),
            ("Several", true)
        );

        Assert.Contains("aria-label=\"Seen: Caramelldansen by Caramell\"", html);
        Assert.Contains("aria-label=\"Not this song: Caramelldansen by Caramell\"", html);
    }

    [Fact]
    public async Task The_form_starts_with_nothing_chosen_so_it_cannot_be_confirmed()
    {
        var html = await RenderAsync(
            Row(PageRowState.Counted, Held()),
            ("Form", new RelatedForm(null))
        );

        Assert.Contains("aria-expanded=\"true\"", html);
        Assert.Matches("class=\"primary\"[^>]*disabled", html);
        Assert.DoesNotContain("checked", html);
        Assert.Contains("~138", html);
    }

    [Fact]
    public async Task A_shift_past_the_range_is_said_and_holds_the_save()
    {
        var form = new RelatedForm(new(RecordingRelation.SpeedUp, 3, false)) { Shift = "14" };
        var html = await RenderAsync(Row(PageRowState.Counted, Held()), ("Form", form));

        Assert.Contains("The shift is -11 to 11 semitones.", html);
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Matches("class=\"primary\"[^>]*disabled", html);
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("-11", true)]
    [InlineData("", false)]
    [InlineData("1.5", false)]
    [InlineData("-12", false)]
    public void The_shift_is_a_whole_number_in_range(string typed, bool complete)
    {
        var form = new RelatedForm(new(RecordingRelation.Sample, 0, true)) { Shift = typed };

        Assert.Equal(complete, form.IsComplete);
    }

    [Fact]
    public async Task A_refused_save_keeps_the_form_open_with_the_reason()
    {
        var form = new RelatedForm(new(RecordingRelation.SpeedUp, 3, false))
        {
            Refusal = "The ledger refused the ruling.",
        };
        var html = await RenderAsync(Row(PageRowState.Counted, Held()), ("Form", form));

        Assert.Contains("The ledger refused the ruling.", html);
        Assert.DoesNotMatch("class=\"primary\"[^>]*disabled", html);
    }

    [Fact]
    public async Task What_came_of_it_is_a_status_under_the_row()
    {
        var html = await RenderAsync(
            Row(PageRowState.Counted, Held()),
            ("Result", "Seen as it stands now.")
        );

        Assert.Matches("role=\"status\" tabindex=\"-1\"[^>]*>Seen as it stands now.", html);
    }

    [Fact]
    public void A_moved_grade_or_key_is_added_to_the_result()
    {
        Assert.Equal(
            " Confidence MEDIUM → HIGH.",
            PageCorrections.Moved(("MEDIUM", "F♯ maj"), ("HIGH", "F♯ maj"))
        );
        Assert.Equal("", PageCorrections.Moved(("HIGH", null), ("HIGH", null)));
    }

    [Fact]
    public void A_page_the_lookup_found_and_the_judge_cited_is_one_row()
    {
        var basis = new VerdictBasis
        {
            Row = 4,
            Confidence = KeyConfidence.Medium,
            Pages = [Held()],
        };
        var cited = new EvidenceSource { Url = Url + "/", RecordedKind = "authoritative" };

        var row = Assert.Single(
            PageRows.Of([new("Hooktheory", LookupStatus.Found, [Looked])], basis, [cited])
        );

        Assert.Equal(
            (PageRowState.Counted, "Caramelldansen by Caramell"),
            (row.State, row.Heading)
        );

        var judgeOnly = Assert.Single(PageRows.Of([], basis, [cited]));

        Assert.Null(judgeOnly.Looked);

        var dropped = Assert.Single(PageRows.Of([], null, [cited with { IsRemoved = true }]));

        Assert.Equal(PageRowState.Rejected, dropped.State);
    }

    [Fact]
    public void The_filter_follows_the_clip_filter_and_says_when_it_is_empty()
    {
        Assert.Equal(TrackFilter.ClipOffBarLine + 1, TrackFilter.PageChanged);
        Assert.Equal(
            "No cited page has changed since its verdict.",
            Crateside.Components.Pages.Tracks.EmptyText(TrackFilter.PageChanged)
        );
        Assert.Equal(
            "Nothing in this view.",
            Crateside.Components.Pages.Tracks.EmptyText(TrackFilter.All)
        );
    }

    private static BasisPage Held(
        PageRelation? related = null,
        PageChange? change = null,
        IReadOnlyList<ReadingSummary>? history = null
    ) =>
        new("Hooktheory", Url, PageTier.Gold, PageStance.Agrees, null, 3)
        {
            Related = related,
            Change = change,
            History = history ?? [],
        };

    private static PageRow Row(PageRowState state, BasisPage? basis) =>
        new(Url, "Hooktheory", state) { Looked = Looked, Basis = basis };

    private static async Task<string> RenderAsync(
        PageRow page,
        params (string Name, object Value)[] extra
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            ["Page"] = page,
            ["Actions"] = new PageEntry.Handlers
            {
                ToggleForm = _ => { },
                Relate = (_, _, _) => Task.FromResult(true),
                Seen = _ => Task.CompletedTask,
                OwnRecording = _ => Task.CompletedTask,
                Unrelate = _ => Task.CompletedTask,
                Reject = _ => Task.CompletedTask,
                Count = _ => Task.CompletedTask,
                Undo = _ => Task.CompletedTask,
            },
        };

        foreach (var (name, value) in extra)
            parameters[name] = value;

        await using var services = new ServiceCollection()
            .AddSingleton<IJSRuntime>(new ActivityRowKeyTests.NoScript())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<PageEntry>(
                ParameterView.FromDictionary(parameters)
            );

            return WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
