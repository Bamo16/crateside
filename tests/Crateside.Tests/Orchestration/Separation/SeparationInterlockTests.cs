using Crateside.Core;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;

namespace Crateside.Tests.Orchestration.Separation;

public sealed class SeparationInterlockTests : IDisposable
{
    private const string TrackKey = "dQw4w9WgXcQ";
    private static readonly DateTimeOffset Launched = new(2026, 8, 13, 22, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n"),
        "jobs.jsonl"
    );

    private readonly FakeProcessProbe _probe = new();

    public void Dispose()
    {
        var directory = Path.GetDirectoryName(_path);

        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private static readonly SeparationPromise ThreeStems = new(3, StemDestination.UnresolvedKey);

    private CratesidePaths Paths =>
        field ??= new CratesidePaths
        {
            StemsKeyIdentified = Path.Combine(Path.GetDirectoryName(_path)!, "Key Identified"),
            StemsUnresolvedKey = Path.Combine(Path.GetDirectoryName(_path)!, "Unresolved Key"),
        };

    // A fresh pair each time, so every test goes through the file the way a restart does.
    private SeparationInterlock Interlock() => new(new JobStore(_path), _probe, Paths);

    /// <summary>A stem on disk as stemforge-cli writes one, tagged with the upload it came from.</summary>
    private string Stem(
        string name,
        string trackKey = TrackKey,
        DateTimeOffset? written = null,
        string? preset = "Vocal - Full"
    )
    {
        Directory.CreateDirectory(Paths.StemsUnresolvedKey);

        var path = Path.Combine(Paths.StemsUnresolvedKey, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        // No preset: a file the separator has written and not yet named or tagged.
        if (preset is not null)
        {
            using var file = TagLib.File.Create(path);

            file.Tag.Comment =
                $"stemforge/0.3.1 | preset: {preset} | date: 2026-09-28 | "
                + $"source: https://www.youtube.com/watch?v={trackKey}";
            file.Save();
        }

        File.SetLastWriteTimeUtc(path, (written ?? Launched.AddMinutes(5)).UtcDateTime);

        return path;
    }

    [Fact]
    public void Nothing_is_live_before_anything_has_run()
    {
        Assert.False(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void A_claimed_separation_is_live()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        _probe.Running[4242] = Launched;

        Assert.True(Interlock().TryGetLive(out var job));
        Assert.Equal(TrackKey, job.TrackKey);
    }

    [Fact]
    public void An_orphan_survives_a_restart_and_is_adopted_rather_than_relaunched()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        _probe.Running[4242] = Launched;

        // crateside restarts; on Windows the child is not killed with its parent.
        var reconciliation = Interlock().Reconcile();

        Assert.Equal(TrackKey, Assert.Single(reconciliation.Adopted).TrackKey);
        Assert.Empty(reconciliation.Abandoned);
        Assert.True(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void An_adoption_is_recorded_on_the_job_and_keeps_the_process()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        _probe.Running[4242] = Launched;

        Interlock().Reconcile();

        Assert.True(new JobStore(_path).TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.NotNull(job.AdoptedAt);
        Assert.Equal(JobStatus.Running, job.Status);
        Assert.Equal(4242, job.ProcessId);
        Assert.Equal(Launched, job.ProcessStartedAt);
        Assert.True(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void An_adopted_run_that_is_gone_by_the_next_restart_is_abandoned()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        _probe.Running[4242] = Launched;
        Interlock().Reconcile();

        _probe.Running.Remove(4242);
        var abandoned = Assert.Single(Interlock().Reconcile().Abandoned);

        Assert.Null(abandoned.AdoptedAt);
        Assert.Equal(JobStatus.Failed, abandoned.Status);
    }

    [Fact]
    public void A_claimed_separation_is_not_adopted()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);

        Assert.True(new JobStore(_path).TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Null(job.AdoptedAt);
    }

    [Fact]
    public void A_process_that_died_without_recording_a_result_is_abandoned_and_strikes()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);

        // The probe knows of no such process: the machine rebooted mid-batch.
        var reconciliation = Interlock().Reconcile();

        var abandoned = Assert.Single(reconciliation.Abandoned);
        Assert.Equal(JobStatus.Failed, abandoned.Status);
        Assert.Equal(1, abandoned.Strikes);
        Assert.Contains("4242", abandoned.Error);
        Assert.False(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void A_recycled_pid_is_not_mistaken_for_our_separation()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);

        // Same id, different process: Windows handed 4242 to something else after the reboot.
        _probe.Running[4242] = Launched.AddHours(9);

        Assert.False(Interlock().TryGetLive(out _));
        Assert.Single(Interlock().Reconcile().Abandoned);
    }

    [Fact]
    public void A_live_pid_with_no_recorded_start_time_is_treated_as_ours()
    {
        // Written by an older crateside that did not record start times.
        new JobStore(_path).Record(
            TrackKey,
            JobStage.Separation,
            JobStatus.Running,
            processId: 4242
        );
        _probe.Running[4242] = Launched;

        Assert.True(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void Releasing_frees_the_gpu()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        _probe.Running[4242] = Launched;

        Interlock().Release(TrackKey);
        _probe.Running.Remove(4242);

        Assert.False(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void A_canceled_run_frees_the_gpu_and_neither_fails_nor_strikes()
    {
        var interlock = Interlock();
        interlock.Claim(TrackKey, processId: 4242, Launched);

        var job = interlock.Cancel(TrackKey, "source swapped");

        Assert.Equal(JobStatus.Canceled, job.Status);
        Assert.Equal(0, job.Strikes);
        Assert.False(job.IsOpen);
    }

    [Fact]
    public void A_reported_failure_strikes_but_a_finished_run_does_not()
    {
        var interlock = Interlock();

        interlock.Claim(TrackKey, processId: 4242, Launched);
        Assert.Equal(1, interlock.Release(TrackKey, error: "cuda out of memory").Strikes);

        interlock.Claim(TrackKey, processId: 4243, Launched);
        Assert.Equal(JobStatus.Succeeded, interlock.Release(TrackKey).Status);
    }

    [Fact]
    public void A_separation_that_finished_while_crateside_was_down_is_recorded_as_succeeded()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, ThreeStems);
        string[] stems =
        [
            Stem("Song (Vocal - Full).flac"),
            Stem("Song (Instrumental - Full).flac"),
            Stem("Song (Drums).flac"),
        ];

        // Restarted after the process ended on its own.
        var reconciliation = Interlock().Reconcile();

        var finished = Assert.Single(reconciliation.Finished);
        Assert.Equal(JobStatus.Succeeded, finished.Job.Status);
        Assert.Equal(stems.Order(), finished.OutputFiles.Order());
        Assert.Empty(reconciliation.Abandoned);
    }

    [Fact]
    public void A_separation_that_ended_short_is_abandoned_with_what_it_wrote()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, ThreeStems);
        Stem("Song (Vocal - Full).flac");

        var abandoned = Assert.Single(Interlock().Reconcile().Abandoned);

        Assert.Equal(JobStatus.Failed, abandoned.Status);
        Assert.Contains("1 file of the 3", abandoned.Error);
    }

    [Fact]
    public void Stems_from_an_earlier_run_of_the_track_do_not_count()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, ThreeStems);
        Stem("Song (Vocal - Full).flac", written: Launched.AddDays(-3));
        Stem("Song (Instrumental - Full).flac", written: Launched.AddDays(-3));
        Stem("Song (Drums).flac");

        Assert.Single(Interlock().Reconcile().Abandoned);
    }

    [Fact]
    public void Another_tracks_stems_do_not_count()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, ThreeStems);
        Stem("Other (Vocal - Full).flac", trackKey: "otherVideo0");
        Stem("Other (Instrumental - Full).flac", trackKey: "otherVideo0");
        Stem("Other (Drums).flac", trackKey: "otherVideo0");

        Assert.Single(Interlock().Reconcile().Abandoned);
    }

    [Fact]
    public void An_adopted_run_keeps_its_promise_and_is_settled_when_it_ends()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, ThreeStems);
        _probe.Running[4242] = Launched;
        Interlock().Reconcile();

        Assert.True(new JobStore(_path).TryGet(TrackKey, JobStage.Separation, out var adopted));
        Assert.Equal(ThreeStems, adopted.Promise);
        Assert.Empty(Interlock().SettleEnded().Finished);

        Stem("Song (Vocal - Full).flac");
        Stem("Song (Instrumental - Full).flac");
        Stem("Song (Drums).flac");
        _probe.Running.Remove(4242);

        var finished = Assert.Single(Interlock().SettleEnded().Finished);
        Assert.Equal(JobStatus.Succeeded, finished.Job.Status);
        Assert.False(Interlock().TryGetLive(out _));
    }

    [Fact]
    public void Reconciling_a_clean_startup_finds_nothing()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched);
        Interlock().Release(TrackKey);

        Assert.False(Interlock().Reconcile().FoundAnything);
    }

    private static readonly SeparationPromise BalancedVocal = new(
        1,
        StemDestination.UnresolvedKey,
        ["vocal_balanced"]
    );

    private static readonly SeparationPromise VocalAndInstrumental = new(
        2,
        StemDestination.UnresolvedKey,
        ["vocal_balanced", "instrumental_full"]
    );

    private static StemPlan Wanting(params string[] presets) => new() { Presets = presets };

    [Fact]
    public void Unticking_the_only_stem_a_cut_is_making_stops_it_and_recycles_what_it_wrote()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, BalancedVocal);
        _probe.Running[4242] = Launched;
        var sibling = Stem("Song (Instrumental - Full).flac", written: Launched.AddDays(-1));
        var otherTrack = Stem("Other (Vocal - Full).flac", trackKey: "otherVideo0");
        var tagged = Stem("Song (Vocal - Balanced).flac", preset: "Vocal - Balanced");
        var untagged = Stem("Song_(Vocals)_model.flac", preset: null);
        var interlock = Interlock();

        var outcome = interlock.Untick(
            TrackKey,
            Wanting("instrumental_full"),
            "vocal_balanced",
            "Vocal - Balanced"
        );

        Assert.Equal(UntickOutcome.Stopped, outcome);
        Assert.Equal([4242], _probe.Stopped);
        Assert.True(new JobStore(_path).TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Equal(JobStatus.Canceled, job.Status);
        Assert.Equal(0, job.Strikes);
        Assert.False(File.Exists(tagged));
        Assert.False(File.Exists(untagged));
        Assert.True(File.Exists(sibling));
        Assert.True(File.Exists(otherTrack));
        Assert.Equal(SeparationInterlock.UntickedMidCut, interlock.TakeStop(TrackKey));
        Assert.Null(interlock.TakeStop(TrackKey));
    }

    [Fact]
    public void A_stopped_cut_is_not_settled_as_a_failure_afterwards()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, BalancedVocal);
        _probe.Running[4242] = Launched;

        Interlock().Untick(TrackKey, Wanting("instrumental_full"), "vocal_balanced", null);

        Assert.False(Interlock().SettleEnded().FoundAnything);
        Assert.True(new JobStore(_path).TryGet(TrackKey, JobStage.Separation, out var job));
        Assert.Equal(JobStatus.Canceled, job.Status);
    }

    [Fact]
    public void Unticking_one_of_several_stems_lets_the_cut_finish_and_drops_that_stem()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, VocalAndInstrumental);
        _probe.Running[4242] = Launched;
        var interlock = Interlock();

        var outcome = interlock.Untick(
            TrackKey,
            Wanting("instrumental_full"),
            "vocal_balanced",
            "Vocal - Balanced"
        );

        Assert.Equal(UntickOutcome.Dropping, outcome);
        Assert.Empty(_probe.Stopped);
        Assert.True(interlock.IsSeparating(TrackKey));

        var vocal = Stem("Song (Vocal - Balanced).flac", preset: "Vocal - Balanced");
        var instrumental = Stem("Song (Instrumental - Full).flac", preset: "Instrumental - Full");

        Assert.Equal([instrumental], interlock.DropUnticked(TrackKey, [vocal, instrumental]));
        Assert.False(File.Exists(vocal));
        Assert.True(File.Exists(instrumental));
    }

    [Fact]
    public void A_stem_ticked_back_on_mid_cut_is_kept()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, VocalAndInstrumental);
        _probe.Running[4242] = Launched;
        var interlock = Interlock();
        interlock.Untick(
            TrackKey,
            Wanting("instrumental_full"),
            "vocal_balanced",
            "Vocal - Balanced"
        );

        interlock.Retick(TrackKey, "Vocal - Balanced");

        var vocal = Stem("Song (Vocal - Balanced).flac", preset: "Vocal - Balanced");
        Assert.Equal([vocal], interlock.DropUnticked(TrackKey, [vocal]));
        Assert.True(File.Exists(vocal));
    }

    [Fact]
    public void Unticking_a_stem_the_running_cut_is_not_making_changes_nothing_about_it()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, BalancedVocal);
        _probe.Running[4242] = Launched;

        var outcome = Interlock().Untick(TrackKey, Wanting("vocal_balanced"), "drums", "Drums");

        Assert.Equal(UntickOutcome.NotRunning, outcome);
        Assert.Empty(_probe.Stopped);
        Assert.True(Interlock().IsSeparating(TrackKey));
    }

    [Fact]
    public void Unticking_on_a_track_that_is_not_being_cut_stops_nothing()
    {
        Interlock().Claim("otherVideo0", processId: 4242, Launched, BalancedVocal);
        _probe.Running[4242] = Launched;

        var outcome = Interlock()
            .Untick(TrackKey, Wanting("instrumental_full"), "vocal_balanced", null);

        Assert.Equal(UntickOutcome.NotRunning, outcome);
        Assert.Empty(_probe.Stopped);
        Assert.True(Interlock().IsSeparating("otherVideo0"));
    }

    [Fact]
    public void A_cut_that_ended_before_it_could_be_stopped_is_left_to_be_settled()
    {
        Interlock().Claim(TrackKey, processId: 4242, Launched, BalancedVocal);
        _probe.Running[4242] = Launched;
        var interlock = new SeparationInterlock(
            new JobStore(_path),
            new RefusingProbe(_probe),
            Paths
        );
        Stem("Song (Vocal - Balanced).flac", preset: "Vocal - Balanced");

        var outcome = interlock.Untick(
            TrackKey,
            Wanting("instrumental_full"),
            "vocal_balanced",
            null
        );

        Assert.Equal(UntickOutcome.Dropping, outcome);
        Assert.Null(interlock.TakeStop(TrackKey));
        _probe.Running.Remove(4242);
        var finished = Assert.Single(Interlock().SettleEnded().Finished);
        Assert.Equal(JobStatus.Succeeded, finished.Job.Status);
    }

    /// <summary>Sees the process running but cannot stop it, as when it exits in between.</summary>
    private sealed class RefusingProbe(FakeProcessProbe inner) : IProcessProbe
    {
        public bool TryGetStartTime(int processId, out DateTimeOffset startedAt) =>
            inner.TryGetStartTime(processId, out startedAt);

        public bool TryStop(int processId, DateTimeOffset startedAt) => false;
    }
}
