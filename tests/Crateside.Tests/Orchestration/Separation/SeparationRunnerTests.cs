using Crateside.Core;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;

namespace Crateside.Tests.Orchestration.Separation;

/// <summary>Driven against a real child process rather than a mocked one.</summary>
public sealed class SeparationRunnerTests : IDisposable
{
    private const string TrackKey = "dQw4w9WgXcQ";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeProcessProbe _probe = new();

    private JobStore Jobs => field ??= new JobStore(Path.Combine(_directory, "jobs.jsonl"));
    private SeparationInterlock Interlock => field ??= new SeparationInterlock(Jobs, _probe);
    private WorkingSet Set => field ??= new WorkingSet(Path.Combine(_directory, "working"));

    /// <summary>Never the real paths: the runner writes to these.</summary>
    private CratesidePaths Paths =>
        field ??= new CratesidePaths
        {
            StemsKeyIdentified = Path.Combine(_directory, "Key Identified"),
            StemsUnresolvedKey = Path.Combine(_directory, "Unresolved Key"),
        };

    public SeparationRunnerTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private static WorkOrder InstrumentalOrder() =>
        WorkOrder.Compose(
            new WorkItem
            {
                PlaylistItemId = "PLI1",
                TrackKey = TrackKey,
                Title = "Yes - Owner of a Lonely Heart",
                Plan = StemPlan.InstrumentalRelease,
            },
            TestLedger.From("does-not-exist")
        );

    private static WorkOrder Order() =>
        WorkOrder.Compose(
            new WorkItem
            {
                PlaylistItemId = "PLI1",
                TrackKey = TrackKey,
                Title = "Yes - Owner of a Lonely Heart",
            },
            TestLedger.From("does-not-exist")
        );

    /// <summary>A stand-in for stemforge-cli that prints what the test wants and exits.</summary>
    private SeparationRunner RunnerPrinting(string stdout, int exitCode = 0)
    {
        var script = FakeCli.Printing(_directory, "fake-stemforge", stdout, exitCode);

        return new SeparationRunner(Interlock, Set, Paths, script);
    }

    [Fact]
    public async Task A_finished_run_reports_the_stems_it_wrote()
    {
        var runner = RunnerPrinting(
            """[{"succeeded":true,"outputFiles":["C:\\Stems\\vocal.flac","C:\\Stems\\instrumental.flac","C:\\Stems\\drums.flac"]}]"""
        );

        var result = await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        // A full Standard recipe's worth; fewer than the recipe asked for is a failure.
        Assert.Equal(SeparationOutcome.Succeeded, result.Outcome);
        Assert.Equal(3, result.OutputFiles.Count);
        Assert.Contains(@"C:\Stems\vocal.flac", result.OutputFiles);
    }

    [Fact]
    public async Task A_finished_run_frees_the_gpu()
    {
        await RunnerPrinting("""[{"succeeded":true,"outputFiles":["v.flac","i.flac","d.flac"]}]""")
            .RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.True(Jobs.TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(0, job.Strikes);
    }

    [Fact]
    public async Task A_finished_run_records_what_it_cut()
    {
        await RunnerPrinting("""[{"succeeded":true,"outputFiles":["v.flac","i.flac","d.flac"]}]""")
            .RunAsync(Order(), TestContext.Current.CancellationToken);

        var finished = Assert.Single(
            Jobs.History(TrackKey),
            update => update.Status is JobStatus.Succeeded
        );

        Assert.Equal(
            "cut vocal_full, instrumental_full and a drum guide (3 files)",
            finished.Summary
        );
    }

    [Fact]
    public async Task A_per_input_failure_is_caught_even_though_the_process_exited_cleanly()
    {
        // The CLI reports a track's failure inside its JSON rather than by failing the run, so
        // trusting the exit code alone would record a success that produced no stems.
        var runner = RunnerPrinting("""[{"succeeded":false,"error":"cuda out of memory"}]""");

        var result = await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Failed, result.Outcome);
        Assert.Equal("cuda out of memory", result.Error);

        Assert.True(Jobs.TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Equal(1, job.Strikes);
    }

    [Fact]
    public async Task A_non_zero_exit_fails_the_run()
    {
        var result = await RunnerPrinting("something went wrong", exitCode: 3)
            .RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Failed, result.Outcome);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task Success_with_no_readable_json_is_not_treated_as_success()
    {
        var result = await RunnerPrinting("Separating...")
            .RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Failed, result.Outcome);
        Assert.Contains("JSON", result.Error);
    }

    [Fact]
    public async Task A_second_separation_is_refused_while_one_is_live()
    {
        Interlock.Claim("otherVideo0", processId: 4242, DateTimeOffset.UnixEpoch);
        _probe.Running[4242] = DateTimeOffset.UnixEpoch;

        var result = await RunnerPrinting("""[{"succeeded":true}]""")
            .RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Refused, result.Outcome);
        Assert.Contains("otherVideo0", result.Error);

        Assert.False(Jobs.TryGet(TrackKey, JobStage.Separation, out _));
    }

    [Fact]
    public async Task Shutting_down_leaves_the_separation_running_and_its_job_open()
    {
        // Long enough that the run is still going when the token trips.
        var script = FakeCli.Write(
            _directory,
            "slow-stemforge",
            windows: """
            @echo off
            ping -n 30 127.0.0.1 > nul
            echo [{"succeeded":true}]
            """,
            unix: """
            sleep 30
            echo '[{"succeeded":true}]'
            """
        );

        var runner = new SeparationRunner(Interlock, Set, Paths, script);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(Order(), cancellation.Token)
        );

        Assert.True(Jobs.TryGet(TrackKey, JobStage.Separation, out var job));
        using var process = System.Diagnostics.Process.GetProcessById(job.ProcessId!.Value);

        try
        {
            Assert.Equal(JobStatus.Running, job.Status);
            Assert.False(process.HasExited);
            Assert.Equal(3, job.Promise!.ExpectedOutputs);
            Assert.Equal(StemDestination.UnresolvedKey, job.Promise.Destination);
            Assert.Equal(["vocal_full", "instrumental_full"], job.Promise.Presets!);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task Unticking_everything_a_running_cut_makes_stops_its_process_and_cancels_it()
    {
        var script = FakeCli.Write(
            _directory,
            "slow-stemforge",
            windows: """
            @echo off
            ping -n 60 127.0.0.1 > nul
            echo [{"succeeded":true}]
            """,
            unix: """
            sleep 60
            echo '[{"succeeded":true}]'
            """
        );
        var interlock = new SeparationInterlock(Jobs, new SystemProcessProbe(), Paths);
        var runner = new SeparationRunner(interlock, Set, Paths, script);
        var ct = TestContext.Current.CancellationToken;

        var running = runner.RunAsync(Order(), ct);
        var job = await LaunchedAsync(ct);

        var outcome = interlock.Untick(
            TrackKey,
            new StemPlan { Presets = ["vocal_balanced"] },
            "vocal_full",
            "Vocal - Full"
        );
        var result = await running.WaitAsync(TimeSpan.FromSeconds(20), ct);

        Assert.Equal(UntickOutcome.Stopped, outcome);
        Assert.Equal(SeparationOutcome.Canceled, result.Outcome);
        Assert.False(new SystemProcessProbe().TryGetStartTime(job.ProcessId!.Value, out _));
        Assert.True(Jobs.TryGet(TrackKey, JobStage.Separation, out var stopped));
        Assert.Equal(JobStatus.Canceled, stopped.Status);
        Assert.Equal(0, stopped.Strikes);
        Assert.False(interlock.TryGetLive(out _));
    }

    /// <summary>The job once the runner has claimed the GPU for its process.</summary>
    private async Task<TrackJob> LaunchedAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (
                Jobs.TryGet(TrackKey, JobStage.Separation, out var job) && job.ProcessId is not null
            )
                return job;

            await Task.Delay(50, ct);
        }

        throw new TimeoutException("the runner never launched its process");
    }

    /// <summary>A stand-in that writes its own argument list out for inspection.</summary>
    private SeparationRunner RunnerEchoingArguments(
        out string argumentsFile,
        ResolvedNameStore? names = null
    )
    {
        argumentsFile = Path.Combine(_directory, "arguments.txt");

        var script = FakeCli.Write(
            _directory,
            "echo-stemforge",
            windows: $$"""
            @echo off
            echo %* > "{{argumentsFile}}"
            echo [{"succeeded":true,"outputFiles":["one.flac","two.flac","three.flac"]}]
            """,
            unix: $$"""
            echo "$@" > '{{argumentsFile}}'
            echo '[{"succeeded":true,"outputFiles":["one.flac","two.flac","three.flac"]}]'
            """
        );

        return new SeparationRunner(Interlock, Set, Paths, script, names);
    }

    /// <summary>A retained download as stemforge-cli leaves it, its provenance naming the video when asked.</summary>
    private string Retained(string? provenanceTrackKey)
    {
        var audio = Path.Combine(Set.Prepare(TrackKey), "Yes - Owner of a Lonely Heart.flac");

        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), audio);

        if (provenanceTrackKey is null)
            return audio;

        using var file = TagLib.File.Create(audio);

        file.Tag.Comment =
            $"stemforge/0.5.1.0 | date: 2026-10-30 | source: https://www.youtube.com/watch?v={provenanceTrackKey}";
        file.Save();

        return audio;
    }

    [Fact]
    public async Task The_retained_download_is_separated_rather_than_fetched_again()
    {
        var audio = Retained(TrackKey);

        var runner = RunnerEchoingArguments(out var argumentsFile);

        await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        var arguments = File.ReadAllText(argumentsFile);

        Assert.Contains(audio, arguments);
        Assert.Contains("--metadata-language en", arguments);
        Assert.DoesNotContain("youtube.com", arguments);
    }

    [Fact]
    public async Task A_retained_download_its_tagging_never_reached_is_fetched_again_by_url()
    {
        // Its stems would carry no source, and the handoff would never find them.
        var audio = Retained(provenanceTrackKey: null);

        var runner = RunnerEchoingArguments(out var argumentsFile);

        await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        var arguments = File.ReadAllText(argumentsFile);

        Assert.DoesNotContain(audio, arguments);
        Assert.Contains($"watch?v={TrackKey}", arguments);
        Assert.Contains("--metadata-language en", arguments);
    }

    [Fact]
    public async Task A_track_named_by_StemForges_own_setting_keeps_asking_it_when_fetched_again()
    {
        var names = new ResolvedNameStore(Path.Combine(_directory, "names.json"));
        names.Save(TrackKey, new ResolvedName { DisplayTitle = "Original", BaseName = "Original" });

        var runner = RunnerEchoingArguments(out var argumentsFile, names);

        await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        var arguments = File.ReadAllText(argumentsFile);

        Assert.Contains($"watch?v={TrackKey}", arguments);
        Assert.DoesNotContain("--metadata-language", arguments);
    }

    [Fact]
    public async Task A_track_named_in_English_is_fetched_again_in_English()
    {
        var names = new ResolvedNameStore(Path.Combine(_directory, "names.json"));
        names.Save(
            TrackKey,
            new ResolvedName
            {
                DisplayTitle = "English",
                BaseName = "English",
                Language = "en",
            }
        );

        var runner = RunnerEchoingArguments(out var argumentsFile, names);

        await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Contains("--metadata-language en", File.ReadAllText(argumentsFile));
    }

    [Fact]
    public async Task A_track_with_nothing_retained_is_still_fetched_by_url()
    {
        var runner = RunnerEchoingArguments(out var argumentsFile);

        await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Contains($"watch?v={TrackKey}", File.ReadAllText(argumentsFile));
    }

    [Fact]
    public async Task A_kept_source_is_no_longer_this_stages_business()
    {
        // The download stage copies it (ADR 0019).
        var audio = Path.Combine(Set.Prepare(TrackKey), "Yes - Owner of a Lonely Heart.flac");

        File.WriteAllText(audio, "the source");

        var runner = RunnerEchoingArguments(out var argumentsFile);

        var result = await runner.RunAsync(
            InstrumentalOrder(),
            TestContext.Current.CancellationToken
        );

        var kept = Path.Combine(
            Paths.DestinationFor(StemDestination.UnresolvedKey),
            "Yes - Owner of a Lonely Heart.flac"
        );

        Assert.False(File.Exists(kept), "separation copied a source it no longer owns");
        Assert.DoesNotContain(kept, result.OutputFiles);
        Assert.DoesNotContain("--keep-source", File.ReadAllText(argumentsFile));
    }

    [Fact]
    public async Task A_run_that_made_less_than_the_recipe_asked_for_has_not_succeeded()
    {
        var runner = RunnerPrinting(
            """[{"succeeded":true,"outputFiles":["C:\\Stems\\Burst Mode (Vocal - Full).flac"]}]"""
        );

        // The usual pair plus a guide: three asked for, one produced.
        var result = await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Failed, result.Outcome);
        Assert.Contains("3 files", result.Error);
        Assert.Contains("produced 1", result.Error);

        Assert.True(Jobs.TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Equal(JobStatus.Failed, job.Status);
    }

    [Fact]
    public async Task More_files_than_asked_for_is_not_a_failure()
    {
        var runner = RunnerPrinting(
            """[{"succeeded":true,"outputFiles":["a.flac","b.flac","c.flac","d.flac"]}]"""
        );

        var result = await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.Equal(SeparationOutcome.Succeeded, result.Outcome);
    }

    [Fact]
    public void The_expected_count_follows_the_recipe_rather_than_any_name()
    {
        // Counted, not name-matched: the names are StemForge's.
        Assert.Equal(3, SeparationRecipe.Standard.ExpectedOutputs);
        // The kept source is not among them: the download stage copies it (ADR 0019).
        Assert.Equal(1, SeparationRecipe.InstrumentalRelease.ExpectedOutputs);
    }

    [Fact]
    public async Task An_ordinary_release_keeps_no_source_either_way()
    {
        File.WriteAllText(Path.Combine(Set.Prepare(TrackKey), "track.flac"), "the source");

        var runner = RunnerEchoingArguments(out var argumentsFile);

        var result = await runner.RunAsync(Order(), TestContext.Current.CancellationToken);

        Assert.DoesNotContain("--keep-source", File.ReadAllText(argumentsFile));
        Assert.DoesNotContain(
            result.OutputFiles,
            f => f.EndsWith("track.flac", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task An_added_source_is_cut_for_drums_from_its_own_file_in_a_run_of_its_own()
    {
        var log = Path.Combine(_directory, "runs.txt");
        var script = FakeCli.Write(
            _directory,
            "log-stemforge",
            windows: $$"""
            @echo off
            echo %* >> "{{log}}"
            echo [{"succeeded":true,"outputFiles":["guide.flac"]}]
            """,
            unix: $$"""
            echo "$@" >> '{{log}}'
            echo '[{"succeeded":true,"outputFiles":["guide.flac"]}]'
            """
        );
        var added = Path.Combine(_directory, "Song (Official Instrumental).flac");
        var order = Order() with
        {
            Recipe = new SeparationRecipe
            {
                Presets = [],
                ExtractDrums = false,
                AddedGuides = [new AddedGuide(added, "Official Instrumental")],
            },
        };

        var result = await new SeparationRunner(Interlock, Set, Paths, script).RunAsync(
            order,
            TestContext.Current.CancellationToken
        );

        var run = Assert.Single(File.ReadAllLines(log));

        Assert.Equal(SeparationOutcome.Succeeded, result.Outcome);
        Assert.Contains(added, run);
        Assert.Contains("--extract-drums", run);
        Assert.Contains("--metadata-language en", run);
        Assert.DoesNotContain("youtube.com", run);
        Assert.Single(result.OutputFiles);
    }
}
