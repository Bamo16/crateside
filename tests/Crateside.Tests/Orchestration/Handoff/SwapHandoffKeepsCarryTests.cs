using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Handoff;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Handoff;

/// <summary>A swap's kept warp and carried clip start outlive an early handoff (#268).</summary>
public sealed class SwapHandoffKeepsCarryTests : IDisposable
{
    private const string NewKey = "kvxwWnyc8R0";

    private static readonly DateTimeOffset Swapped = new(2026, 12, 9, 19, 38, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly CratesidePaths _paths;
    private readonly FakeTimeProvider _time = new(Swapped.AddHours(-1));
    private readonly JobStore _jobs;
    private readonly KeptWarps _kept;
    private readonly SwapCarryStore _carries = new();
    private readonly HandoffDrainer _drainer;

    public SwapHandoffKeepsCarryTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_directory, "Staging"),
            StemsKeyIdentified = Path.Combine(_directory, "Key Identified"),
            StemsUnresolvedKey = Path.Combine(_directory, "Unresolved Key"),
            DataRoot = Path.Combine(_directory, "data"),
        };

        Directory.CreateDirectory(_paths.StemsKeyIdentified);

        _jobs = new JobStore(Path.Combine(_directory, "jobs.jsonl"), _time);
        _kept = new KeptWarps(_paths, new WrittenWarps());
        _drainer = new HandoffDrainer(
            _ledger,
            new HandoffRunner(_paths),
            new HandoffSelector(_jobs, _paths),
            _jobs,
            Options.Create(_paths),
            new TrackInstructionStore(_ledger),
            new ResolvedNameStore(_paths),
            keptWarps: _kept,
            swapCarries: _carries
        );
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private void Cut(string preset)
    {
        var path = Path.Combine(_paths.StemsKeyIdentified, $"Song ({preset}).flac");

        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);

        file.Tag.Comment =
            $"stemforge/0.2.1.1 | preset: {preset} | date: 2026-09-23 | "
            + $"source: https://www.youtube.com/watch?v={NewKey}";
        file.Save();
    }

    private string KeepAWarp()
    {
        var folder = Path.Combine(_paths.KeptWarpsFolder, NewKey);
        var file = Path.Combine(folder, "Drums.flac.asd");

        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "kept");
        File.SetLastWriteTimeUtc(file, Swapped.UtcDateTime);
        Directory.SetLastWriteTimeUtc(folder, Swapped.UtcDateTime);

        return folder;
    }

    private void Carry() =>
        _carries.Save(
            NewKey,
            new CarriedSwap(
                "zZvHa6-d8mw",
                CarryKind.ClipStartOnly,
                35.03,
                ClipStartPending: true,
                null,
                [],
                Swapped
            )
        );

    [Fact]
    public async Task An_early_handoff_before_the_new_separation_ends_keeps_the_warp_and_the_clip_start()
    {
        // The old upload's separation ended before the swap; the new one has not run yet.
        _jobs.Record(NewKey, JobStage.Separation, JobStatus.Succeeded);
        var folder = KeepAWarp();
        Carry();
        Cut("Vocal - Full");
        _time.SetUtcNow(Swapped.AddMinutes(4));

        var tick = await _drainer.DrainOnceAsync(TestContext.Current.CancellationToken);

        Assert.True(tick.IsSuccess);
        Assert.True(File.Exists(Path.Combine(folder, "Drums.flac.asd")));
        Assert.True(_carries.Of(NewKey)!.ClipStartPending);
    }

    [Fact]
    public async Task The_new_separation_of_a_swapped_track_is_looked_for_under_the_tracks_own_key()
    {
        const string playlist = "zZvHa6-d8mw";
        new TrackInstructionStore(_ledger).SetSourceUrl(
            playlist,
            $"https://music.youtube.com/watch?v={NewKey}"
        );
        // Jobs are recorded under the track's key; the stems are tagged with the upload's.
        _jobs.Record(playlist, JobStage.Separation, JobStatus.Succeeded);
        var folder = KeepAWarp();
        Carry();
        Cut("Vocal - Full");
        _time.SetUtcNow(Swapped.AddMinutes(4));

        var tick = await _drainer.DrainOnceAsync(TestContext.Current.CancellationToken);

        Assert.True(tick.IsSuccess);
        Assert.True(File.Exists(Path.Combine(folder, "Drums.flac.asd")));
        Assert.True(_carries.Of(NewKey)!.ClipStartPending);
    }

    [Fact]
    public async Task The_handoff_after_the_new_separation_ends_clears_them()
    {
        _jobs.Record(NewKey, JobStage.Separation, JobStatus.Succeeded);
        var folder = KeepAWarp();
        Carry();
        _time.SetUtcNow(Swapped.AddMinutes(6));
        _jobs.Record(NewKey, JobStage.Separation, JobStatus.Succeeded);
        Cut("Drums");

        var tick = await _drainer.DrainOnceAsync(TestContext.Current.CancellationToken);

        Assert.True(tick.IsSuccess);
        Assert.False(Directory.Exists(folder));
        Assert.False(_carries.Of(NewKey)!.ClipStartPending);
    }
}
