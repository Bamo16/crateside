using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Warps;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Warps;

/// <summary>The one-time repair of the written-warp records a rename used to drop (ADR 0122).</summary>
public sealed class RenameRecordRepairTests : IDisposable
{
    private static readonly DateTimeOffset RenamedAt = new(2026, 11, 18, 0, 31, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly CratesidePaths _paths;
    private readonly WrittenWarps _written = new();
    private readonly ActionLog _actions;

    public RenameRecordRepairTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_root, "Staging"),
            ActionsFile = Path.Combine(_root, "actions.jsonl"),
            RenameRecordRepairFile = Path.Combine(_root, "repaired.done"),
        };
        Directory.CreateDirectory(_paths.StagingFolder);
        _actions = new ActionLog(_paths, new FakeTimeProvider(RenamedAt));
        _actions.Record("renamed", UserActionKind.Renamed, "New name");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void A_clip_with_Warp_off_in_a_renamed_track_is_recorded_as_unwarped()
    {
        var stem = Stem("Renamed (Drums).flac", Off(), RenamedAt.AddDays(-1));

        var (recorded, left) = Repair().Run();

        Assert.Equal([stem], recorded);
        Assert.Empty(left);
        Assert.True(_written.Of(stem) is { IsUnwarped: true });
    }

    [Fact]
    public void A_warp_written_minutes_after_the_stem_landed_is_recorded_as_an_auto_warp()
    {
        var stem = Stem("Renamed (Bass).flac", On(), RenamedAt.AddDays(-1), minutesAfterLanding: 3);

        Assert.Equal([stem], Repair().Run().Recorded);
        Assert.True(_written.IsAutoWarp(stem));
    }

    [Fact]
    public void A_warp_written_long_after_the_stem_landed_is_left_as_the_users()
    {
        var stem = Stem(
            "Renamed (Vocal).flac",
            On(),
            RenamedAt.AddDays(-1),
            minutesAfterLanding: 90
        );

        var (recorded, left) = Repair().Run();

        Assert.Empty(recorded);
        Assert.Equal([stem], left);
        Assert.Null(_written.Ever(stem));
    }

    [Fact]
    public void A_warp_saved_after_the_rename_is_left_as_the_users()
    {
        var stem = Stem(
            "Renamed (Piano).flac",
            On(),
            RenamedAt.AddHours(2),
            minutesAfterLanding: 2
        );

        Assert.Equal([stem], Repair().Run().Left);
    }

    [Fact]
    public void A_stem_that_has_a_record_or_whose_track_was_not_renamed_is_not_touched()
    {
        var recorded = Stem(
            "Renamed (Keys).flac",
            On(),
            RenamedAt.AddDays(-1),
            minutesAfterLanding: 1
        );
        var other = Stem("Other (Drums).flac", Off(), RenamedAt.AddDays(-1), track: "other");

        _written.RecordBorrowed(recorded, "elsewhere.flac");

        var (done, left) = Repair().Run();

        Assert.Empty(done);
        Assert.Empty(left);
        Assert.Null(_written.Ever(other));
        Assert.Equal("elsewhere.flac", _written.Ever(recorded)?.From);
    }

    [Fact]
    public void It_runs_once()
    {
        var repair = Repair();

        Assert.False(repair.HasRun);
        repair.Run();
        Assert.True(repair.HasRun);
    }

    private RenameRecordRepair Repair() =>
        new(_paths, _actions, _written)
        {
            TrackOf = audio => Path.GetFileName(audio).StartsWith("Other") ? "other" : "renamed",
        };

    private static AnalysisFile Saved() =>
        AnalysisFile.Read(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "sidecar-clicks-unsaved.asd")
        );

    private static byte[] Off() =>
        (Saved() with { IsDefaultClipSaved = true, Warp = Warp.Off(0) }).ToBytes();

    private static byte[] On() =>
        (
            Saved() with
            {
                IsDefaultClipSaved = true,
                Warp = new Warp
                {
                    IsWarped = true,
                    Markers = [new(0.1, 0), new(2.1, 4), new(2.11, 4.02)],
                },
            }
        ).ToBytes();

    private string Stem(
        string name,
        byte[] sidecar,
        DateTimeOffset landed,
        int minutesAfterLanding = 0,
        string track = "renamed"
    )
    {
        var path = Path.Combine(_paths.StagingFolder, name);

        File.WriteAllBytes(path, [1, 2, 3]);
        File.WriteAllBytes($"{path}.asd", sidecar);
        File.SetCreationTimeUtc(path, landed.UtcDateTime);
        File.SetLastWriteTimeUtc($"{path}.asd", landed.UtcDateTime.AddMinutes(minutesAfterLanding));

        return path;
    }
}
