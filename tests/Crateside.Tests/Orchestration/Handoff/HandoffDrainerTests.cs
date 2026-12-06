using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Handoff;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Orchestration.Handoff;

/// <summary>One pass of the handoff: which track's stems go, under what name, and what the job says.</summary>
public sealed class HandoffDrainerTests : IDisposable
{
    private const string TrackKey = "_DiMKyZwaA0";
    private const string StemName = "Moe Shop - HARDCODED (Vocal - Full).flac";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly CratesidePaths _paths;
    private readonly JobStore _jobs;
    private readonly TrackInstructionStore _instructions;
    private readonly HandoffDrainer _drainer;

    public HandoffDrainerTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_directory, "Staging"),
            StemsKeyIdentified = Path.Combine(_directory, "Key Identified"),
            StemsUnresolvedKey = Path.Combine(_directory, "Unresolved Key"),
            DataRoot = Path.Combine(_directory, "data"),
        };

        Directory.CreateDirectory(_paths.StemsKeyIdentified);

        _jobs = new JobStore(Path.Combine(_directory, "jobs.jsonl"));
        _instructions = new TrackInstructionStore(_ledger);
        _drainer = new HandoffDrainer(
            _ledger,
            new HandoffRunner(_paths),
            new HandoffSelector(_jobs, _paths),
            _jobs,
            Options.Create(_paths),
            _instructions,
            new ResolvedNameStore(_paths)
        );
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    /// <summary>A stem in the cut root carrying the track's video ID in its StemForge provenance.</summary>
    private string Cut(string fileName)
    {
        var path = Path.Combine(_paths.StemsKeyIdentified, fileName);

        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);

        file.Tag.Comment =
            "stemforge/0.2.1.1 | preset: Vocal - Full | date: 2026-09-23 | "
            + $"source: https://www.youtube.com/watch?v={TrackKey}";
        file.Save();

        return path;
    }

    private string Staged(string name) => Path.Combine(_paths.StagingFolder, name);

    private Task<StageTick> DrainAsync() =>
        _drainer.DrainOnceAsync(TestContext.Current.CancellationToken);

    private TrackJob Job()
    {
        Assert.True(_jobs.TryGet(TrackKey, JobStage.Handoff, out var job));

        return job;
    }

    [Fact]
    public async Task Nothing_waiting_is_idle()
    {
        var tick = await DrainAsync();

        Assert.Equal(StageOutcome.Idle, tick.Outcome);
        Assert.False(_jobs.TryGet(TrackKey, JobStage.Handoff, out _));
    }

    [Fact]
    public async Task A_tracks_stems_land_in_staging_under_its_song()
    {
        var stem = Cut(StemName);
        _ledger.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse("2026-10-01T00:00:00+00:00"),
                Song = "moe shop - hardcoded",
                Artist = "Moe Shop",
                Title = "HARDCODED",
                SourceUrl = $"https://music.youtube.com/watch?v={TrackKey}",
                Confidence = KeyConfidence.High,
                Center = new TonalCenter("A", DiatonicMode.Aeolian),
            }
        );

        var tick = await DrainAsync();

        Assert.True(tick.IsSuccess);
        Assert.Equal("moe shop - hardcoded", tick.Subject);
        Assert.Null(tick.Note);
        Assert.False(File.Exists(stem));
        Assert.True(File.Exists(Staged(StemName)));
        Assert.Equal(JobStatus.Succeeded, Job().Status);
    }

    [Fact]
    public async Task A_name_the_person_gave_is_the_name_the_stems_are_staged_under()
    {
        Cut(StemName);
        _instructions.SetName(TrackKey, "Moe Shop - HARDCODED (Extended)");

        await DrainAsync();

        Assert.True(File.Exists(Staged("Moe Shop - HARDCODED (Extended) (Vocal - Full).flac")));
    }

    [Fact]
    public async Task A_stem_already_in_staging_fails_the_job_and_moves_nothing()
    {
        var stem = Cut(StemName);
        Directory.CreateDirectory(_paths.StagingFolder);
        File.WriteAllText(Staged(StemName), "staged before");

        var tick = await DrainAsync();

        Assert.False(tick.IsSuccess);
        Assert.Contains("already in staging", Job().Error);
        Assert.Equal(JobStatus.Failed, Job().Status);
        Assert.True(File.Exists(stem));
        Assert.Equal("staged before", File.ReadAllText(Staged(StemName)));
    }

    [Fact]
    public async Task A_track_whose_separation_failed_is_not_handed_off()
    {
        var stem = Cut(StemName);
        _jobs.Record(TrackKey, JobStage.Separation, JobStatus.Failed, error: "out of memory");

        var tick = await DrainAsync();

        Assert.Equal(StageOutcome.Idle, tick.Outcome);
        Assert.True(File.Exists(stem));
    }
}
