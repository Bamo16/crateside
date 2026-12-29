using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Playlist;
using Crateside.Core.WorkLists;

namespace Crateside.Tests.WorkLists;

/// <summary>The action log's word that a track was moved to the library reaches the work lists (#219).</summary>
public sealed class MovedToLibraryTests : IDisposable
{
    private const string Track = "OwGuSPXPyX4";

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    public MovedToLibraryTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task A_track_moved_to_the_library_is_finished_with_none_of_its_files_left_there()
    {
        var actions = new ActionLog(
            new CratesidePaths { ActionsFile = Path.Combine(_directory, "actions.jsonl") }
        );
        var intake = new IntakeStore(_ledger);
        intake.Record([
            new WorkItem
            {
                TrackKey = Track,
                Title = "Moe Shop - HARDCODED",
                AddedAt = DateTimeOffset.Parse("2026-09-23T18:56:00+00:00"),
            },
        ]);
        var service = UnreadableWorkLists.In(_directory, _ledger, intake, out _, actions);

        var before = await service.ReadAsync(TestContext.Current.CancellationToken);
        actions.Record(Track, UserActionKind.MovedToLibrary);
        var after = await service.ReadAsync(TestContext.Current.CancellationToken);

        Assert.False(Assert.Single(before.Items).Inventory.IsFinished);
        Assert.True(Assert.Single(after.Items).Inventory.IsFinished);
    }
}
