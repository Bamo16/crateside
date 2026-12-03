using System.Text.Json;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;

namespace Crateside.Tests.Orchestration.Separation;

public sealed class SeparationSelectorTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private JobStore Jobs => field ??= new JobStore(Path.Combine(_directory, "jobs.jsonl"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private static readonly KeyLedger NoLedger = TestLedger.From("does-not-exist");

    /// <summary>A queue whose separation work list is these tracks: judged, no stems, not held.</summary>
    private static WorkListsView View(params WorkItem[] awaitingSeparation) =>
        new()
        {
            Items = awaitingSeparation,
            Outstanding = [],
            FullyProcessed = [],
            AwaitingKey = [],
            AwaitingSeparation = awaitingSeparation,
        };

    private KeyLedger JudgedAs(string confidence, params string[] trackKeys)
    {
        var path = Path.Combine(_directory, "runs.jsonl");

        Directory.CreateDirectory(_directory);
        File.WriteAllLines(path, trackKeys.Select(v => Line(v, confidence)));

        return TestLedger.From(path);
    }

    private static string Line(string trackKey, string confidence) =>
        JsonSerializer.Serialize(
            new
            {
                timestamp = "2026-08-16T00:00:00+00:00",
                song = $"artist - {trackKey}",
                artist = "Artist",
                title = trackKey,
                source_url = $"https://music.youtube.com/watch?v={trackKey}",
                verdict = new { key = confidence == "WITHHELD" ? null : "C major", confidence },
            }
        );

    private static WorkItem Item(string trackKey, bool unavailable = false) =>
        new()
        {
            PlaylistItemId = $"PLI-{trackKey}",
            TrackKey = trackKey,
            Title = $"Track {trackKey}",
            IsUnavailable = unavailable,
        };

    [Fact]
    public void An_empty_queue_yields_nothing()
    {
        Assert.False(new SeparationSelector(Jobs).TryPickNext(View(), NoLedger, out _));
    }

    [Fact]
    public void A_track_with_no_verdict_cannot_be_picked_because_it_is_not_awaiting_separation()
    {
        // The guard is structural: an unjudged track never reaches the work list.
        var unjudged = Item("aaaaaaaaaaa");

        var view = new WorkListsView
        {
            Items = [unjudged],
            Outstanding = [unjudged],
            FullyProcessed = [],
            AwaitingKey = [],
            AwaitingSeparation = [],
        };

        Assert.False(new SeparationSelector(Jobs).TryPickNext(view, NoLedger, out _));
    }

    [Fact]
    public void The_first_track_awaiting_separation_is_picked()
    {
        var picked = new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb")),
            NoLedger,
            out var order
        );

        Assert.True(picked);
        Assert.Equal("aaaaaaaaaaa", order.TrackKey);
    }

    [Fact]
    public void A_track_we_already_separated_is_not_separated_again()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Succeeded);

        var picked = new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb")),
            NoLedger,
            out var order
        );

        Assert.True(picked);
        Assert.Equal("bbbbbbbbbbb", order.TrackKey);
    }

    [Theory]
    [InlineData(JobStatus.Running)]
    [InlineData(JobStatus.Queued)]
    public void A_track_already_in_flight_is_skipped(JobStatus status)
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, status);

        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb")),
            NoLedger,
            out var order
        );

        Assert.Equal("bbbbbbbbbbb", order.TrackKey);
    }

    [Fact]
    public void A_failure_is_retried()
    {
        Jobs.Record(
            "aaaaaaaaaaa",
            JobStage.Separation,
            JobStatus.Failed,
            error: "cuda out of memory"
        );

        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa")),
            NoLedger,
            out var order
        );

        Assert.Equal("aaaaaaaaaaa", order.TrackKey);
    }

    [Fact]
    public void A_track_that_keeps_failing_is_eventually_left_alone()
    {
        for (var i = 0; i < SeparationSelector.DefaultMaxStrikes; i++)
            Jobs.Record(
                "aaaaaaaaaaa",
                JobStage.Separation,
                JobStatus.Failed,
                error: "cuda out of memory"
            );

        Assert.False(
            new SeparationSelector(Jobs).TryPickNext(View(Item("aaaaaaaaaaa")), NoLedger, out _)
        );
    }

    [Fact]
    public void Giving_up_on_one_track_does_not_block_the_rest_of_the_queue()
    {
        for (var i = 0; i < SeparationSelector.DefaultMaxStrikes; i++)
            Jobs.Record(
                "aaaaaaaaaaa",
                JobStage.Separation,
                JobStatus.Failed,
                error: "cuda out of memory"
            );

        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb")),
            NoLedger,
            out var order
        );

        Assert.Equal("bbbbbbbbbbb", order.TrackKey);
    }

    [Fact]
    public void A_re_cut_asked_for_after_the_last_success_puts_it_back_in_line()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Succeeded);

        var item = Item("aaaaaaaaaaa");

        Assert.False(new SeparationSelector(Jobs).TryPickNext(View(item), NoLedger, out _));

        var asked = item with { CutRequestedAt = DateTimeOffset.UtcNow.AddMinutes(1) };

        Assert.True(new SeparationSelector(Jobs).TryPickNext(View(asked), NoLedger, out _));
    }

    [Fact]
    public void Canceling_puts_a_track_back_in_line_rather_than_striking_it()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Canceled);

        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa")),
            NoLedger,
            out var order
        );

        Assert.Equal("aaaaaaaaaaa", order.TrackKey);
    }

    [Fact]
    public void An_upstream_deleted_video_is_never_attempted()
    {
        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa", unavailable: true), Item("bbbbbbbbbbb")),
            NoLedger,
            out var order
        );

        Assert.Equal("bbbbbbbbbbb", order.TrackKey);
    }

    [Fact]
    public void The_strike_limit_is_configurable_for_a_track_that_deserves_more_patience()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Failed, error: "transient");

        Assert.False(
            new SeparationSelector(Jobs, maxStrikes: 1).TryPickNext(
                View(Item("aaaaaaaaaaa")),
                NoLedger,
                out _
            )
        );
        Assert.True(
            new SeparationSelector(Jobs, maxStrikes: 2).TryPickNext(
                View(Item("aaaaaaaaaaa")),
                NoLedger,
                out _
            )
        );
    }

    [Fact]
    public void A_withheld_verdict_still_separates_into_unresolved_key()
    {
        // WITHHELD is a verdict, and Unresolved Key is for exactly that.
        var picked = new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa")),
            JudgedAs("WITHHELD", "aaaaaaaaaaa"),
            out var order
        );

        Assert.True(picked);
        Assert.Equal(StemDestination.UnresolvedKey, order.Destination);
    }

    [Fact]
    public void A_taggable_verdict_separates_into_key_identified()
    {
        new SeparationSelector(Jobs).TryPickNext(
            View(Item("aaaaaaaaaaa")),
            JudgedAs("HIGH", "aaaaaaaaaaa"),
            out var order
        );

        Assert.Equal(StemDestination.KeyIdentified, order.Destination);
    }

    [Fact]
    public void A_track_already_separated_with_untagged_stems_is_listed_as_not_picked()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Succeeded);

        var decisions = new SeparationSelector(Jobs).Decisions(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb"))
        );

        Assert.Equal(
            new Selection.Skipped(SkipCause.AlreadyDone),
            decisions.Single(d => d.TrackKey is "aaaaaaaaaaa").Selection
        );
        Assert.IsType<Selection.Picked>(
            decisions.Single(d => d.TrackKey is "bbbbbbbbbbb").Selection
        );
    }

    [Fact]
    public void Each_reason_a_separation_is_skipped_is_named()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Running);

        for (var i = 0; i < SeparationSelector.DefaultMaxStrikes; i++)
        {
            Jobs.Record("bbbbbbbbbbb", JobStage.Separation, JobStatus.Failed, error: "cuda");
        }

        var decisions = new SeparationSelector(Jobs).Decisions(
            View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb"), Item("ccccccccccc", unavailable: true))
        );

        Assert.Equal(
            [SkipCause.InFlight, SkipCause.GaveUp, SkipCause.Unavailable],
            decisions.Select(d => ((Selection.Skipped)d.Selection).Cause)
        );
    }

    [Fact]
    public void A_track_waiting_on_lrclib_is_held_out_of_the_line_and_says_why()
    {
        var view = View(Item("aaaaaaaaaaa") with { AwaitingLookup = true }, Item("bbbbbbbbbbb"));
        var selector = new SeparationSelector(Jobs);

        Assert.Equal(
            new Selection.Skipped(SkipCause.AwaitingLookup),
            selector.Decisions(view).Single(d => d.TrackKey is "aaaaaaaaaaa").Selection
        );
        Assert.Equal(["bbbbbbbbbbb"], selector.Line(view).Select(item => item.TrackKey));
    }

    [Fact]
    public void A_cut_the_person_asked_for_is_not_held_for_lrclib()
    {
        var asked = Item("aaaaaaaaaaa") with
        {
            AwaitingLookup = true,
            CutRequestedAt = DateTimeOffset.Parse(
                "2026-12-03T00:00:00Z",
                System.Globalization.CultureInfo.InvariantCulture
            ),
        };

        Assert.True(new SeparationSelector(Jobs).TryPickNext(View(asked), NoLedger, out _));
    }

    [Fact]
    public void A_running_separation_says_it_is_in_flight_rather_than_waiting_on_lrclib()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Running);

        var decision = new SeparationSelector(Jobs)
            .Decisions(View(Item("aaaaaaaaaaa") with { AwaitingLookup = true }))
            .Single();

        Assert.Equal(new Selection.Skipped(SkipCause.InFlight), decision.Selection);
    }

    [Fact]
    public void The_line_is_exactly_the_decisions_that_were_picked()
    {
        Jobs.Record("aaaaaaaaaaa", JobStage.Separation, JobStatus.Succeeded);
        var view = View(Item("aaaaaaaaaaa"), Item("bbbbbbbbbbb"));
        var selector = new SeparationSelector(Jobs);

        Assert.Equal(
            selector
                .Decisions(view)
                .Where(d => d.Selection is Selection.Picked)
                .Select(d => d.TrackKey),
            selector.Line(view).Select(item => item.TrackKey)
        );
    }
}
