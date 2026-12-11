using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Plans;
using Crateside.Core.Tracks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Verdict;

public sealed class BarJudgingTests : IDisposable
{
    private const string TrackKey = "barsrun0001";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeTimeProvider _time = new(
        DateTimeOffset.Parse("2026-12-05T10:00:00+00:00")
    );

    private readonly WorkingSet _set;
    private readonly JobStore _jobs;
    private readonly VerdictControl _control;
    private readonly FakeDownloads _downloads = new();

    public BarJudgingTests()
    {
        Directory.CreateDirectory(_directory);

        _set = new WorkingSet(Path.Combine(_directory, "working"));
        _jobs = new JobStore(Path.Combine(_directory, "jobs.jsonl"));
        _control = new VerdictControl(
            new PauseStore(Path.Combine(_directory, "paused.json")),
            _time
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    /// <summary>A drainer standing only on what a run from bars touches.</summary>
    private BarJudging BarsFor(IVerdictJudge judge) =>
        new(
            new VerdictDrainer(
                null!,
                null!,
                judge,
                null!,
                null!,
                null!,
                _jobs,
                _control,
                null!,
                null!,
                _set,
                null!,
                null!,
                null!,
                Options.Create(new JudgeOptions { Kind = JudgeKind.ClaudeCode }),
                _time
            ),
            _set,
            new DownloadRunner(_downloads),
            _time
        );

    private static WorkOrder Order() =>
        new()
        {
            TrackKey = TrackKey,
            Title = "Artist - Song",
            SourceUrl = $"https://music.youtube.com/watch?v={TrackKey}",
            Destination = StemDestination.UnresolvedKey,
        };

    private static JudgeDirection Direction(string? audio) =>
        new([new RunWindow(30, 60, "drop", WindowAsker.User)], null, null, audio);

    /// <summary>Starts a run and waits for it to finish, from the run's own change signal.</summary>
    private static async Task<BarRun> RunToEndAsync(BarJudging bars, JudgeDirection direction)
    {
        var finished = new TaskCompletionSource<BarRun>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        bars.Changed += () =>
        {
            if (bars.Of(TrackKey) is { IsRunning: false } run)
                finished.TrySetResult(run);
        };

        Assert.True(bars.TryStart(Order(), direction));

        return await finished.Task.WaitAsync(
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken
        );
    }

    [Fact]
    public void A_file_keyed_track_judges_under_its_track_key_not_a_watch_url()
    {
        var order = BarJudging.OrderFor(
            new TrackRow
            {
                TrackKey = "file~25edb68200c05e82",
                Title = "Dave Wise - Lockjaw's Saga",
            }
        );

        Assert.Equal("track:file~25edb68200c05e82", order.SourceUrl);
    }

    [Fact]
    public void A_youtube_track_judges_under_its_watch_url()
    {
        var order = BarJudging.OrderFor(
            new TrackRow
            {
                TrackKey = "dQw4w9WgXcQ",
                Title = "Rick Astley - Never Gonna Give You Up",
            }
        );

        Assert.Equal("https://music.youtube.com/watch?v=dQw4w9WgXcQ", order.SourceUrl);
    }

    [Fact]
    public void A_stated_source_wins_over_the_track_key()
    {
        var order = BarJudging.OrderFor(
            new TrackRow
            {
                TrackKey = "dQw4w9WgXcQ",
                Title = "Artist - Song",
                StatedSourceUrl = "https://music.youtube.com/watch?v=otherUpload",
            }
        );

        Assert.Equal("https://music.youtube.com/watch?v=otherUpload", order.SourceUrl);
    }

    [Fact]
    public void The_working_sets_full_mix_is_preferred_over_the_one_kept_in_the_library()
    {
        var kept = Path.Combine(_directory, "kept.flac");
        File.WriteAllText(kept, "audio");
        var held = Path.Combine(_set.Prepare(TrackKey), "source.flac");
        File.WriteAllText(held, "audio");

        var audio = BarsFor(new FakeJudge()).AudioFor(Row(kept));

        Assert.Equal(held, audio);
    }

    [Fact]
    public void The_full_mix_kept_in_the_library_is_used_when_the_working_set_has_none()
    {
        var kept = Path.Combine(_directory, "kept.flac");
        File.WriteAllText(kept, "audio");

        Assert.Equal(kept, BarsFor(new FakeJudge()).AudioFor(Row(kept)));
    }

    [Fact]
    public void A_kept_full_mix_gone_from_disk_means_downloading_again()
    {
        var gone = Path.Combine(_directory, "gone.flac");

        Assert.Null(BarsFor(new FakeJudge()).AudioFor(Row(gone)));
    }

    private static TrackRow Row(string keptSource) =>
        new()
        {
            TrackKey = TrackKey,
            Title = "Artist - Song",
            Samples =
            [
                new TrackSample
                {
                    Label = "Source",
                    Kind = StemKind.Source,
                    Path = keptSource,
                },
            ],
        };

    [Fact]
    public async Task A_run_without_audio_downloads_the_full_mix_again_and_judges_over_it()
    {
        var judge = new FakeJudge();

        var run = await RunToEndAsync(BarsFor(judge), Direction(audio: null));

        Assert.True(run.Outcome!.IsSuccess);
        Assert.Contains(Order().SourceUrl, Assert.Single(_downloads.Requests).Arguments);
        Assert.EndsWith("Artist - Song.flac", judge.AudioSeen);
        Assert.Equal(_time.GetUtcNow(), run.FinishedAt);
    }

    [Fact]
    public async Task A_full_mix_that_cannot_be_downloaded_again_fails_the_run_without_judging()
    {
        _downloads.Fails = true;
        var judge = new FakeJudge();

        var run = await RunToEndAsync(BarsFor(judge), Direction(audio: null));

        Assert.False(run.Outcome!.IsSuccess);
        Assert.StartsWith("the full mix could not be downloaded again", run.Outcome.Error);
        Assert.Null(judge.AudioSeen);
    }

    [Fact]
    public async Task The_folder_made_for_the_run_is_discarded_and_one_already_there_is_kept()
    {
        var bars = BarsFor(new FakeJudge());

        await RunToEndAsync(bars, Direction(audio: null));

        Assert.DoesNotContain(TrackKey, _set.TrackKeys);

        _set.Prepare(TrackKey);
        await RunToEndAsync(BarsFor(new FakeJudge()), Direction(audio: null));

        Assert.Contains(TrackKey, _set.TrackKeys);
    }

    [Fact]
    public async Task A_run_with_audio_judges_over_it_without_downloading()
    {
        var audio = Path.Combine(_directory, "held.flac");
        var judge = new FakeJudge();

        await RunToEndAsync(BarsFor(judge), Direction(audio));

        Assert.Empty(_downloads.Requests);
        Assert.Equal(audio, judge.AudioSeen);
    }

    [Fact]
    public async Task A_second_start_while_a_run_is_going_is_refused()
    {
        var gate = new TaskCompletionSource();
        var judge = new FakeJudge { Waits = gate.Task };
        var bars = BarsFor(judge);
        var direction = Direction(Path.Combine(_directory, "held.flac"));
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bars.Changed += () =>
        {
            if (bars.Of(TrackKey) is { IsRunning: false })
                finished.TrySetResult();
        };

        Assert.True(bars.TryStart(Order(), direction));
        Assert.False(bars.TryStart(Order(), direction));
        Assert.True(bars.Of(TrackKey)!.IsRunning);

        // Let the run end and wait for it, so it is not still writing jobs.jsonl when Dispose deletes the folder.
        gate.SetResult();
        await finished.Task.WaitAsync(
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken
        );
    }

    [Fact]
    public async Task A_judge_that_throws_ends_the_run_as_failed_rather_than_going_forever()
    {
        var judge = new FakeJudge { Throws = new InvalidOperationException("session broke") };

        var run = await RunToEndAsync(
            BarsFor(judge),
            Direction(Path.Combine(_directory, "held.flac"))
        );

        Assert.False(run.IsRunning);
        Assert.Equal("session broke", run.Outcome!.Error);
    }

    [Fact]
    public async Task The_windows_the_judge_asks_for_and_a_resume_are_kept_on_the_run()
    {
        var asked = new RunWindow(90, 120, "chorus", WindowAsker.Judge);
        var judge = new FakeJudge
        {
            Steps =
            [
                new JudgeStep.Judging(),
                new JudgeStep.JudgeAsked([asked]),
                new JudgeStep.Resuming("no verdict"),
            ],
        };

        var run = await RunToEndAsync(
            BarsFor(judge),
            Direction(Path.Combine(_directory, "held.flac"))
        );

        Assert.True(run.Resumed);
        Assert.IsType<JudgeStep.Resuming>(run.Step);
        Assert.Equal(_time.GetUtcNow(), run.JudgeAskedAt);
        Assert.Equal([Direction(null).Windows[0], asked], run.Windows);
    }

    private sealed class FakeJudge : IVerdictJudge
    {
        public string? AudioSeen { get; private set; }

        public Task? Waits { get; init; }

        public Exception? Throws { get; init; }

        public IReadOnlyList<JudgeStep> Steps { get; init; } = [];

        public async Task<VerdictResult> JudgeAsync(
            WorkOrder order,
            JudgeDirection? direction,
            Action<JudgeStep> onStep,
            CancellationToken ct = default
        )
        {
            AudioSeen = direction?.Audio;

            if (Waits is { } waits)
                await waits;

            foreach (var step in Steps)
                onStep(step);

            return Throws is { } thrown ? throw thrown : VerdictResult.Succeeded();
        }
    }

    private sealed class FakeDownloads : IProcessRunner
    {
        public List<ProcessRequest> Requests { get; } = [];

        public bool Fails { get; set; }

        public Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);

            if (Fails)
                return Task.FromResult(
                    new ProcessOutcome
                    {
                        ExitCode = 1,
                        StandardOutput = string.Empty,
                        StandardError = "HTTP Error 403: Forbidden",
                    }
                );

            var into = request.Arguments[request.Arguments.ToList().IndexOf("--output") + 1];
            var path = Path.Combine(into, "Artist - Song.flac");

            File.WriteAllText(path, "audio");

            return Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = 0,
                    StandardOutput = JsonSerializer.Serialize(
                        new[] { new { succeeded = true, path } }
                    ),
                    StandardError = string.Empty,
                }
            );
        }
    }
}
