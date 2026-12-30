using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>ADR 0128: Premium is required before the download, and a bad session pauses.</summary>
public sealed class PremiumSessionTests : IDisposable
{
    private const string Video = "x3U22KHsrqE";
    private const string Added = "QC0BBgOdspo";
    private const string Fetched = "Artist - Song.flac";

    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero)
    );

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly Core.Ledger.LedgerStore _ledger = TestLedger.Store();
    private readonly Stemforge _stemforge = new();
    private readonly TrackInstructionStore _instructions;
    private readonly JobStore _jobs;
    private readonly WorkingSet _set;
    private readonly CratesidePaths _paths;
    private readonly PremiumSession _premium;
    private readonly DownloadRunner _runner;
    private readonly DownloadSelector _selector;
    private readonly DownloadDrainer _drainer;

    public PremiumSessionTests()
    {
        Directory.CreateDirectory(_directory);

        _jobs = new JobStore(Path.Combine(_directory, "jobs.jsonl"), _time);
        _set = new WorkingSet(Path.Combine(_directory, "working"));
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_directory, "staging"),
            LibraryFolder = Path.Combine(_directory, "library"),
            StemsKeyIdentified = Path.Combine(_directory, "identified"),
            StemsUnresolvedKey = Path.Combine(_directory, "unresolved"),
            PremiumFile = Path.Combine(_directory, "premium.json"),
        };
        _instructions = new TrackInstructionStore(_ledger);
        _premium = Session();
        _runner = new DownloadRunner(_stemforge, premium: _premium);
        _selector = new DownloadSelector(_jobs, _set, _paths, time: _time, premium: _premium);
        _drainer = new DownloadDrainer(
            _ledger,
            null!,
            _runner,
            _selector,
            _jobs,
            _set,
            Options.Create(_paths),
            _time,
            _premium
        );
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private PremiumSession Session() => new(_paths, _stemforge, _instructions, time: _time);

    private static WorkItem Item(string trackKey = Video, StemPlan? plan = null) =>
        new()
        {
            PlaylistItemId = $"PLI-{trackKey}",
            TrackKey = trackKey,
            Title = "Artist - Song",
            Plan = plan ?? StemPlan.Default,
        };

    private static WorkListsView View(params WorkItem[] items) =>
        new()
        {
            Items = items,
            Outstanding = items,
            FullyProcessed = [],
            AwaitingKey = [],
            AwaitingSeparation = [],
        };

    private Task<StageTick> DrainAsync(params WorkItem[] items) =>
        _drainer.DrainOnceAsync(View(items), TestContext.Current.CancellationToken);

    private TrackJob Job(string trackKey = Video)
    {
        Assert.True(_jobs.TryGet(trackKey, JobStage.Download, out var job));

        return job;
    }

    private bool Required(int request) =>
        _stemforge.Requests[request].Arguments.Contains("--require-premium");

    [Fact]
    public async Task A_youtube_fetch_asks_for_premium()
    {
        await DrainAsync(Item());

        Assert.True(Required(0));
        Assert.Equal(JobStatus.Succeeded, Job().Status);
    }

    [Fact]
    public async Task A_site_other_than_youtube_is_not_asked_for_premium()
    {
        await _runner.RunAsync(
            "https://soundcloud.com/artist/song",
            _directory,
            ct: TestContext.Current.CancellationToken
        );

        Assert.False(Required(0));
    }

    [Theory]
    [InlineData("AccountNotPremium", "AccountNotPremium", SessionOutcome.AccountNotPremium)]
    [InlineData("NotSignedIn", "NotSignedIn", SessionOutcome.NotSignedIn)]
    [InlineData("CookiesUnreadable", "CookiesUnreadable", SessionOutcome.CookiesUnreadable)]
    [InlineData("SessionUndetermined", "Undetermined", SessionOutcome.Undetermined)]
    // No cookie source: StemForge runs no check and reports NotApplicable.
    [InlineData("NotApplicable", null, SessionOutcome.NoCookieSource)]
    public async Task A_bad_session_is_tried_twice_then_pauses_with_the_track_still_owed(
        string status,
        string? check,
        SessionOutcome reason
    )
    {
        _stemforge.Refuse(status, check);

        var tick = await DrainAsync(Item());

        Assert.Equal(StageOutcome.Held, tick.Outcome);
        Assert.Equal(2, _stemforge.Requests.Count);
        Assert.Equal(reason, _premium.Pause?.Reason);
        Assert.Equal(JobStatus.Held, Job().Status);
        Assert.Equal(0, Job().Strikes);
        Assert.Null(_set.AcquisitionFor(Video));
        Assert.Equal([Video], _selector.Waiting(View(Item())));

        var next = await DrainAsync(Item(), Item(Added));

        Assert.Equal(StageOutcome.Idle, next.Outcome);
        Assert.Equal(2, _stemforge.Requests.Count);
    }

    [Fact]
    public async Task A_session_that_answers_the_second_time_pauses_nothing()
    {
        _stemforge.Refuse("NotSignedIn", "NotSignedIn", times: 1);

        var tick = await DrainAsync(Item());

        Assert.True(tick.IsSuccess);
        Assert.Null(_premium.Pause);
        Assert.Equal(JobStatus.Succeeded, Job().Status);
    }

    [Theory]
    [InlineData("NoPremiumLadder")]
    [InlineData("SourceHasNoPremiumAudio")]
    public async Task An_upload_without_premium_parks_with_nothing_fetched(string status)
    {
        _stemforge.Refuse(status, "Premium");

        await DrainAsync(Item());

        Assert.Equal(2, _stemforge.Requests.Count);
        Assert.Null(_premium.Pause);
        Assert.False(_set.TryGetSource(Video, out _));
        var acquisition = _set.AcquisitionFor(Video)!;
        Assert.True(acquisition is { Stops: true, NothingFetched: true });
        Assert.Equal(0, Job().Strikes);

        Assert.Equal(StageOutcome.Idle, (await DrainAsync(Item())).Outcome);
    }

    [Fact]
    public async Task An_upload_that_has_premium_the_second_time_is_fetched_and_not_parked()
    {
        _stemforge.Refuse("NoPremiumLadder", "Premium", times: 1);

        var tick = await DrainAsync(Item());

        Assert.True(tick.IsSuccess);
        Assert.True(_set.TryGetSource(Video, out _));
        Assert.False(_premium.Stops(_set.AcquisitionFor(Video)));
    }

    [Fact]
    public async Task An_added_source_with_no_answer_is_asked_for_premium_and_then_waits_for_one()
    {
        var item = Item(plan: AddedPlan(asOffered: false));
        _set.Prepare(Video);
        File.WriteAllText(Path.Combine(_set.Prepare(Video), Fetched), "audio");
        _stemforge.Refuse("NoPremiumLadder", "Premium");

        await DrainAsync(item);

        Assert.True(Required(0));
        Assert.True(_set.AcquisitionFor(Added) is { NothingFetched: true });
        Assert.Equal(StageOutcome.Idle, (await DrainAsync(item)).Outcome);

        await DrainAsync(Item(plan: AddedPlan(asOffered: true)));

        Assert.False(Required(_stemforge.Requests.Count - 1));
    }

    private static StemPlan AddedPlan(bool asOffered) =>
        new()
        {
            Presets = [],
            AddedSources =
            [
                new AddedSource
                {
                    TrackKey = Added,
                    Label = "A Cappella",
                    AsOffered = asOffered,
                },
            ],
        };

    [Fact]
    public async Task A_bad_session_found_by_an_add_begins_the_pause_and_the_next_press_reads_the_upload()
    {
        _stemforge.ProbeStatus = "NotSignedIn";
        var probe = new SourceProbe(_stemforge, premium: _premium);

        var first = await probe.ReadForAddAsync(Watch, TestContext.Current.CancellationToken);

        Assert.True(first.BeganPause);
        // Asked once: the fault is not tried again at a press.
        Assert.Single(_stemforge.Requests);
        Assert.Equal(SessionOutcome.NotSignedIn, _premium.Pause?.Reason);
        Assert.True(
            (await probe.ReadForAddAsync(Watch, TestContext.Current.CancellationToken)).IsReadable
        );
    }

    private const string Watch = $"https://music.youtube.com/watch?v={Video}";

    private TrackAdd Adder() =>
        new(
            _ledger,
            _instructions,
            new SourceProbe(_stemforge, premium: _premium),
            new ResolvedNameStore(Path.Combine(_directory, "names.json"))
        );

    [Fact]
    public async Task A_track_added_anyway_has_its_upload_accepted()
    {
        _stemforge.ProbeStatus = "NoPremiumLadder";
        var ct = TestContext.Current.CancellationToken;

        Assert.NotNull((await Adder().ApplyAsync(Video, [], ct: ct)).Shortfall);
        Assert.True((await Adder().ApplyAsync(Video, [], anyway: true, ct)).Succeeded);

        Assert.Equal(Video, Assert.Single(_instructions.Read()).AcceptedUpload);
    }

    [Fact]
    public async Task While_paused_a_track_is_added_without_a_question_and_nothing_is_accepted()
    {
        _stemforge.ProbeStatus = "NoPremiumLadder";
        _premium.Refused(SessionOutcome.NotSignedIn);

        var outcome = await Adder()
            .ApplyAsync(Video, [], ct: TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Null(Assert.Single(_instructions.Read()).AcceptedUpload);
    }

    [Theory]
    [InlineData("NoPremiumLadder", "Premium", 2, "this upload has no Premium audio")]
    [InlineData("NotSignedIn", "NotSignedIn", 1, "YouTube downloads are paused")]
    public async Task A_backfill_says_why_and_stops_once_downloads_pause(
        string status,
        string check,
        int tried,
        string error
    )
    {
        _stemforge.Refuse(status, check);
        var backfill = new SourceBackfill(_ledger, _set, _runner, _time, _paths);

        var results = await backfill.RunAsync(
            [Video, Added],
            ct: TestContext.Current.CancellationToken
        );

        Assert.Equal(tried, results.Count);
        Assert.All(results, result => Assert.Equal(error, result.Error));
    }

    [Theory]
    [InlineData("NoPremiumLadder", "Premium", VerdictResult.MixRefused)]
    [InlineData(
        "NotSignedIn",
        "NotSignedIn",
        "YouTube downloads are paused: not signed in to YouTube. The full mix is not on disk, so nothing was judged"
    )]
    public async Task A_run_from_bars_that_cannot_fetch_its_mix_says_why(
        string status,
        string check,
        string error
    )
    {
        _stemforge.Refuse(status, check);
        using var runs = new BarJudging(null!, _set, _runner, _time);
        var done = new TaskCompletionSource();
        runs.Changed += () =>
        {
            if (runs.Of(Video) is { IsRunning: false })
                done.TrySetResult();
        };

        runs.TryStart(
            new WorkOrder
            {
                TrackKey = Video,
                Title = "Artist - Song",
                SourceUrl = Watch,
                Destination = StemDestination.KeyIdentified,
            },
            new JudgeDirection([], null, null, null)
        );
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(error, runs.Of(Video)!.Outcome!.Error);
    }

    [Fact]
    public async Task Use_it_anyway_fetches_the_parked_upload_without_the_flag()
    {
        _stemforge.Refuse("NoPremiumLadder", "Premium");
        await DrainAsync(Item());

        _instructions.AcceptUpload(Video, Video);
        _set.AcceptAcquisition(Video);
        await DrainAsync(Item() with { AcceptedUpload = Video });

        Assert.False(Required(2));
        Assert.True(_set.TryGetSource(Video, out _));
        Assert.True(_set.AcquisitionFor(Video)!.IsAccepted);
    }

    [Fact]
    public async Task A_track_missed_while_the_session_is_good_is_a_failed_download_tried_twice()
    {
        _stemforge.Refuse("PremiumNotSelected", "Premium");

        var tick = await DrainAsync(Item());

        Assert.False(tick.IsSuccess);
        Assert.Equal(2, _stemforge.Requests.Count);
        Assert.Null(_premium.Pause);
        Assert.Equal(JobStatus.Failed, Job().Status);
        Assert.Equal(1, Job().Strikes);
        Assert.Null(_set.AcquisitionFor(Video));
    }

    [Fact]
    public async Task An_unconfirmed_shortfall_is_an_ordinary_failed_download()
    {
        _stemforge.Refuse("Unconfirmed", "Unknown");

        await DrainAsync(Item());

        Assert.Single(_stemforge.Requests);
        Assert.Null(_premium.Pause);
        Assert.Equal(JobStatus.Failed, Job().Status);
    }

    [Fact]
    public async Task An_added_source_is_fetched_without_the_flag()
    {
        var plan = new StemPlan
        {
            Presets = [],
            AddedSources =
            [
                new AddedSource
                {
                    TrackKey = Added,
                    Label = "A Cappella",
                    AsOffered = true,
                },
            ],
        };

        await DrainAsync(Item(plan: plan));

        Assert.False(Required(0));
        Assert.Contains(
            $"https://music.youtube.com/watch?v={Added}",
            _stemforge.Requests[0].Arguments
        );
    }

    [Fact]
    public async Task The_pause_survives_a_restart_and_premium_ends_it()
    {
        _premium.Refused(SessionOutcome.NotSignedIn);

        var restarted = Session();
        Assert.Equal(SessionOutcome.NotSignedIn, restarted.Pause?.Reason);

        _stemforge.Session = "Unknown";
        var still = await restarted.CheckAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SessionOutcome.NotSignedIn, still?.Reason);
        Assert.NotNull(still?.UnansweredAt);
        Assert.Contains("session", _stemforge.Requests[^1].Arguments);

        _stemforge.Session = "Premium";
        Assert.Null(await restarted.CheckAsync(TestContext.Current.CancellationToken));
        Assert.Null(Session().Pause);
    }

    [Fact]
    public async Task A_paused_session_is_checked_again_after_a_quarter_hour()
    {
        _premium.Refused(SessionOutcome.NotSignedIn);
        _stemforge.Session = "Premium";

        _time.Advance(TimeSpan.FromMinutes(14));
        Assert.NotNull(await _premium.CheckIfDueAsync(TestContext.Current.CancellationToken));
        Assert.Empty(_stemforge.Requests);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await _premium.CheckIfDueAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Choosing_non_premium_ends_the_pause_and_nothing_is_asked_paused_or_parked()
    {
        _premium.Refused(SessionOutcome.NoCookieSource);

        _premium.Choose(PremiumAudio.NonPremium);

        Assert.Null(_premium.Pause);
        Assert.Equal(PremiumAudio.NonPremium, Session().Audio);

        await DrainAsync(Item());

        Assert.False(Required(0));
        Assert.True(_set.AcquisitionFor(Video)!.IsAccepted);

        _premium.Refused(SessionOutcome.NotSignedIn);
        Assert.Null(_premium.Pause);
        Assert.False(
            _premium.Stops(new Acquisition { PremiumStatus = PremiumStatus.NoPremiumLadder })
        );
    }

    [Fact]
    public async Task A_track_parked_with_its_file_stays_parked_and_is_not_fetched_again()
    {
        File.WriteAllText(Path.Combine(_set.Prepare(Video), Fetched), "audio");
        _set.SaveAcquisition(
            Video,
            new Acquisition { PremiumStatus = PremiumStatus.NoPremiumLadder }
        );

        var tick = await DrainAsync(Item());

        Assert.Equal(StageOutcome.Idle, tick.Outcome);
        Assert.True(_premium.Stops(_set.AcquisitionFor(Video)));
        Assert.True(_set.TryGetSource(Video, out _));
    }

    [Fact]
    public void Separation_waits_for_the_download_stage_to_fetch_the_source()
    {
        var awaits = _premium.AwaitsDownload(_set, _jobs);
        var selector = new SeparationSelector(_jobs, awaitsDownload: awaits);
        var view = View(Item()) with { AwaitingSeparation = [Item()] };

        Assert.Empty(selector.Line(view));

        File.WriteAllText(Path.Combine(_set.Prepare(Video), Fetched), "audio");

        Assert.Single(selector.Line(view));
    }

    [Theory]
    [InlineData(PremiumAudio.Premium, false)]
    [InlineData(PremiumAudio.NonPremium, true)]
    public async Task Separation_hands_stemforge_a_youtube_url_only_with_non_premium(
        PremiumAudio audio,
        bool passed
    )
    {
        _premium.Choose(audio);
        var called = Path.Combine(_directory, "called");
        var script = FakeCli.Printing(_directory, "fake-separate", "[]", 1);
        var runner = new SeparationRunner(
            new SeparationInterlock(_jobs, new FakeProcessProbe()),
            _set,
            _paths,
            script,
            premium: _premium
        );

        var result = await runner.RunAsync(
            WorkOrder.Compose(Item(), TestLedger.From(called)),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            passed ? SeparationOutcome.Failed : SeparationOutcome.Canceled,
            result.Outcome
        );
    }

    [Fact]
    public async Task An_untagged_kept_file_is_cut_as_it_is_and_never_removed_or_fetched_again()
    {
        var kept = Path.Combine(_set.Prepare(Video), Fetched);
        File.WriteAllText(kept, "audio");
        var asked = Path.Combine(_directory, "asked");
        var script = FakeCli.Write(
            _directory,
            "fake-cut",
            windows: $"@echo off\r\nif \"%~2\"==\"--help\" goto help\r\necho %* > \"{asked}\"\r\necho []\r\nexit /b 0\r\n:help\r\necho --source-url",
            unix: $"if [ \"$2\" = --help ]; then echo --source-url; else echo \"$@\" > '{asked}'; echo '[]'; fi"
        );
        var runner = new SeparationRunner(
            new SeparationInterlock(_jobs, new FakeProcessProbe()),
            _set,
            _paths,
            script,
            premium: _premium
        );

        await runner.RunAsync(
            WorkOrder.Compose(Item(), TestLedger.From("does-not-exist")),
            TestContext.Current.CancellationToken
        );

        Assert.True(File.Exists(kept));
        var arguments = File.ReadAllText(asked);
        Assert.Contains(Fetched, arguments);
        Assert.Contains("--source-url", arguments);
        Assert.Empty(_stemforge.Requests);
    }

    [Fact]
    public async Task A_swap_asks_for_premium_and_a_refusal_offers_nothing()
    {
        const string url = "https://music.youtube.com/watch?v=" + Added;
        _stemforge.Refuse("NoPremiumLadder", "Premium");
        var mix = Path.Combine(_directory, "mix.flac");
        File.WriteAllText(mix, "mix");
        var offers = new SwapOffers(
            _runner,
            null!,
            new Kept(mix),
            _paths,
            null!,
            null!,
            TimeProvider.System
        );

        Assert.Null(await offers.BeginMeasure(Video, Added, url));

        Assert.True(Required(0));
        Assert.Contains("no Premium", offers.ProblemOf(Video));
    }

    [Theory]
    [InlineData(
        "NoPremiumLadder",
        "Premium",
        "That upload has no Premium audio, so it was not measured against the mix. The swap below starts the track over, and asks you about the audio there."
    )]
    [InlineData(
        "NotSignedIn",
        "NotSignedIn",
        "YouTube downloads are paused: not signed in to YouTube. Nothing was swapped."
    )]
    public async Task A_refused_swap_says_why_under_its_box(
        string status,
        string check,
        string said
    )
    {
        _stemforge.Refuse(status, check);
        var mix = Path.Combine(_directory, "mix.flac");
        File.WriteAllText(mix, "mix");
        var offers = new SwapOffers(
            _runner,
            null!,
            new Kept(mix),
            _paths,
            null!,
            null!,
            TimeProvider.System
        );

        await offers.BeginMeasure(Video, Added, "https://music.youtube.com/watch?v=" + Added);

        Assert.Equal(said, offers.ProblemOf(Video));
    }

    [Fact]
    public void The_backfill_says_what_it_could_not_download_and_why()
    {
        BackfillResult[] failures =
        [
            new("a", "this upload has no Premium audio") { NoPremium = true },
            new("b", "the video is private"),
            new("c", "this upload has no Premium audio") { NoPremium = true },
            new("d", "YouTube downloads are paused") { Paused = true },
        ];

        var said = BackfillWords.Problems(failures, filled: 8, total: 21, key => $"Song {key}");

        Assert.Equal(
            [
                "No Premium on the upload, 2: Song a, Song c",
                "Stopped after 11: YouTube downloads are paused. The other 10 were not tried.",
                "Song b: the video is private",
            ],
            said
        );
    }

    [Fact]
    public async Task The_source_backfill_asks_for_premium_and_keeps_nothing_refused()
    {
        _stemforge.Refuse("NoPremiumLadder", "Premium");
        var backfill = new SourceBackfill(_ledger, _set, _runner, _time, _paths);

        var results = await backfill.RunAsync([Video], ct: TestContext.Current.CancellationToken);

        Assert.True(Required(0));
        Assert.Contains("no Premium", Assert.Single(results).Error);
        Assert.False(_set.TryGetSource(Video, out _));
    }

    [Fact]
    public async Task Judging_from_bars_asks_for_premium_and_says_why_it_was_refused()
    {
        _stemforge.Refuse("NoPremiumLadder", "Premium");
        var bars = new BarJudging(null!, _set, _runner, _time);
        var finished = new TaskCompletionSource<BarRun>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        bars.Changed += () =>
        {
            if (bars.Of(Video) is { IsRunning: false } run)
                finished.TrySetResult(run);
        };

        bars.TryStart(
            WorkOrder.Compose(Item(), TestLedger.From("does-not-exist")),
            new JudgeDirection([], null, null, null)
        );
        var run = await finished.Task.WaitAsync(
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken
        );

        Assert.True(Required(0));
        Assert.Contains("no Premium", run.Outcome!.Error);
    }

    [Theory]
    [InlineData("AccountNotPremium", false)]
    [InlineData("NoPremiumLadder", true)]
    public async Task The_add_form_blames_the_upload_only_for_the_uploads_shortfall(
        string status,
        bool fallsShort
    )
    {
        _stemforge.ProbeStatus = status;

        var probed = await new SourceProbe(_stemforge, premium: _premium).ReadAsync(
            "https://music.youtube.com/watch?v=" + Video,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(fallsShort, probed.FallsShort);
    }

    private sealed class Kept(string path) : ISourceLocator
    {
        public string? PathOf(string trackKey) => path;
    }

    /// <summary>stemforge-cli: downloads, refuses, checks the session or lists formats as told.</summary>
    private sealed class Stemforge : IProcessRunner
    {
        private (string Status, string? Check)? _refusal;
        private int _refusals;

        public List<ProcessRequest> Requests { get; } = [];

        public string Session { get; set; } = "Premium";

        public string? ProbeStatus { get; set; }

        public void Refuse(string status, string? check, int times = int.MaxValue) =>
            (_refusal, _refusals) = ((status, check), times);

        public Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            var args = request.Arguments.ToList();

            if (args[0] is "session")
                return Says(
                    JsonSerializer.Serialize(new { outcome = Session, message = "" }),
                    Session is "Premium" ? 0 : 1
                );

            if (args.Contains("--list-formats"))
                return Says(
                    JsonSerializer.Serialize(
                        new[]
                        {
                            new
                            {
                                succeeded = true,
                                premiumShortfall = true,
                                premiumStatus = ProbeStatus,
                            },
                        }
                    ),
                    0
                );

            if (
                args.Contains("--require-premium")
                && _refusal is var (status, check)
                && _refusals-- > 0
            )
                return Says(
                    JsonSerializer.Serialize(
                        new[]
                        {
                            new
                            {
                                succeeded = false,
                                error = $"no Premium audio format is offered ({status})",
                                premiumShortfall = true,
                                premiumStatus = status,
                                sessionCheck = check,
                            },
                        }
                    ),
                    1
                );

            var into = args[args.IndexOf("--output") + 1];
            Directory.CreateDirectory(into);
            var path = Path.Combine(into, Fetched);
            File.WriteAllText(path, "audio");

            return Says(JsonSerializer.Serialize(new[] { new { succeeded = true, path } }), 0);
        }

        private static Task<ProcessOutcome> Says(string stdout, int exitCode) =>
            Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = exitCode,
                    StandardOutput = stdout,
                    StandardError = string.Empty,
                }
            );
    }
}
