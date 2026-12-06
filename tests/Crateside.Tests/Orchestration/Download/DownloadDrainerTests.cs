using System.Text.Json;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Download;

public sealed class DownloadDrainerTests : IDisposable
{
    private const string Fresh = "x3U22KHsrqE";
    private const string Attached = "QC0BBgOdspo";
    private const string FileKeyed = "file~25edb68200c05e82";
    private const string Fetched = "Artist - Song.flac";

    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero)
    );

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly FakeStemforge _stemforge = new();
    private readonly JobStore _jobs;
    private readonly WorkingSet _set;
    private readonly CratesidePaths _paths;
    private readonly DownloadDrainer _drainer;

    public DownloadDrainerTests()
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
        };
        _drainer = new DownloadDrainer(
            _ledger,
            null!,
            new DownloadRunner(_stemforge),
            new DownloadSelector(_jobs, _set, _paths, time: _time),
            _jobs,
            _set,
            Options.Create(_paths),
            _time
        );
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static WorkItem Item(string trackKey, StemPlan? plan = null) =>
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

    private static StemPlan KeepingTheSource => new() { Presets = [], KeepSource = true };

    private Task<StageTick> DrainAsync(params WorkItem[] items) =>
        _drainer.DrainOnceAsync(View(items), TestContext.Current.CancellationToken);

    private TrackJob Job(string trackKey)
    {
        Assert.True(_jobs.TryGet(trackKey, JobStage.Download, out var job));

        return job;
    }

    private string? LastSummary(string trackKey) => _jobs.History(trackKey)[^1].Summary;

    private string HeldSource(string trackKey)
    {
        var held = Path.Combine(_set.Prepare(trackKey), Fetched);
        File.WriteAllText(held, "audio");

        return held;
    }

    [Fact]
    public async Task Nothing_owed_is_idle_and_fetches_nothing()
    {
        var tick = await DrainAsync();

        Assert.Equal(StageOutcome.Idle, tick.Outcome);
        Assert.Empty(_stemforge.Requests);
    }

    [Fact]
    public async Task A_track_with_no_audio_is_fetched_into_its_working_set()
    {
        var tick = await DrainAsync(Item(Fresh));

        Assert.True(tick.IsSuccess);
        var request = Assert.Single(_stemforge.Requests);
        Assert.Contains(Item(Fresh).WatchUrl, request.Arguments);
        Assert.Contains(_set.Prepare(Fresh), request.Arguments);
        Assert.Equal(JobStatus.Succeeded, Job(Fresh).Status);
        Assert.False(_set.AcquisitionFor(Fresh)!.IsAccepted);
    }

    [Fact]
    public async Task A_fetch_stemforge_refuses_fails_the_job_with_its_error()
    {
        _stemforge.Error = "Video unavailable";

        var tick = await DrainAsync(Item(Fresh));

        Assert.False(tick.IsSuccess);
        var job = Job(Fresh);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Contains("Video unavailable", job.Error);
        Assert.Null(LastSummary(Fresh));
    }

    [Fact]
    public async Task A_kept_source_held_in_the_working_set_is_copied_to_the_stems_folder()
    {
        HeldSource(Fresh);

        var tick = await DrainAsync(Item(Fresh, KeepingTheSource));

        Assert.True(tick.IsSuccess);
        Assert.Empty(_stemforge.Requests);
        Assert.True(File.Exists(Path.Combine(_paths.StemsUnresolvedKey, Fetched)));
        Assert.Equal("kept the source as a sample", LastSummary(Fresh));
    }

    [Fact]
    public async Task A_kept_source_already_in_staging_is_not_copied_again()
    {
        HeldSource(Fresh);
        Directory.CreateDirectory(_paths.StagingFolder);
        File.WriteAllText(Path.Combine(_paths.StagingFolder, Fetched), "audio");

        var tick = await DrainAsync(Item(Fresh, KeepingTheSource));

        Assert.True(tick.IsSuccess);
        Assert.False(Directory.Exists(_paths.StemsUnresolvedKey));
        Assert.Equal("kept the source as a sample, which was already filed", LastSummary(Fresh));
    }

    [Fact]
    public async Task A_kept_source_of_a_file_keyed_track_that_cannot_be_stamped_is_not_left_behind()
    {
        HeldSource(FileKeyed);

        var tick = await DrainAsync(Item(FileKeyed, KeepingTheSource));

        Assert.False(tick.IsSuccess);
        Assert.StartsWith("the kept source could not be stamped", Job(FileKeyed).Error);
        Assert.False(File.Exists(Path.Combine(_paths.StemsUnresolvedKey, Fetched)));
    }

    [Fact]
    public async Task An_added_source_lands_in_the_stems_folder_named_with_its_label()
    {
        var plan = new StemPlan
        {
            Presets = ["vocal_full"],
            AddedSources = [new AddedSource { TrackKey = Attached, Label = "A Cappella" }],
        };

        var tick = await DrainAsync(Item(Fresh, plan));

        Assert.True(tick.IsSuccess);
        Assert.Contains(
            $"https://music.youtube.com/watch?v={Attached}",
            Assert.Single(_stemforge.Requests).Arguments
        );
        Assert.Single(Directory.EnumerateFiles(_paths.StemsUnresolvedKey, "*(A Cappella).flac"));
        Assert.Equal(JobStatus.Succeeded, Job(Attached).Status);
    }

    [Fact]
    public async Task An_added_source_that_cannot_be_marked_with_its_type_is_removed_for_the_retry()
    {
        var plan = new StemPlan
        {
            Presets = ["vocal_full"],
            AddedSources =
            [
                new AddedSource
                {
                    TrackKey = Attached,
                    Label = "A Cappella",
                    Type = SampleType.Vocal,
                },
            ],
        };

        var tick = await DrainAsync(Item(Fresh, plan));

        Assert.False(tick.IsSuccess);
        Assert.StartsWith("downloaded, but could not be marked Vocal", Job(Attached).Error);
        Assert.Empty(Directory.EnumerateFiles(_paths.StemsUnresolvedKey));
    }

    /// <summary>stemforge-cli: writes the file into --output and reports it, or reports the error set.</summary>
    private sealed class FakeStemforge : IProcessRunner
    {
        public List<ProcessRequest> Requests { get; } = [];

        public string? Error { get; set; }

        public Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);

            if (Error is { } error)
                return Task.FromResult(
                    new ProcessOutcome
                    {
                        ExitCode = 1,
                        StandardOutput = JsonSerializer.Serialize(
                            new[] { new { succeeded = false, error } }
                        ),
                        StandardError = string.Empty,
                    }
                );

            var into = request.Arguments[request.Arguments.ToList().IndexOf("--output") + 1];
            Directory.CreateDirectory(into);
            var path = Path.Combine(into, Fetched);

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
