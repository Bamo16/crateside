using Crateside.Core;
using Crateside.Core.Ledger;

namespace Crateside.Tests;

public sealed class HeldFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("crateside-held-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        // The ledger's database may still be held by its pool; the temp folder is cleared in its own time.
        catch (IOException) { }
    }

    [Fact]
    public void A_refused_move_is_tried_again_after_longer_waits()
    {
        var waits = new List<TimeSpan>();
        var tries = 0;

        HeldFile.Retry(
            () =>
            {
                if (++tries < 3)
                    throw new UnauthorizedAccessException();
            },
            waits.Add
        );

        Assert.Equal(3, tries);
        Assert.Equal([TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100)], waits);
    }

    [Fact]
    public void A_file_that_stays_held_still_throws()
    {
        var tries = 0;

        Assert.Throws<IOException>(() =>
            HeldFile.Retry(
                () =>
                {
                    tries++;
                    throw new IOException();
                },
                _ => { }
            )
        );

        Assert.Equal(6, tries);
    }

    [Fact]
    public async Task The_ledger_is_exported_once_whatever_held_its_file_lets_go()
    {
        using var store = new LedgerStore(Path.Combine(_root, "ledger.db"), TimeProvider.System);
        // Warm, so the export under test reaches its move well inside the hold.
        store.Export();
        File.WriteAllText(store.ExportPath!, "old");
        var held = new FileStream(
            store.ExportPath!,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read
        );
        var release = Task.Run(
            async () =>
            {
                await Task.Delay(400, TestContext.Current.CancellationToken);
                await held.DisposeAsync();
            },
            TestContext.Current.CancellationToken
        );

        store.Export();
        await release;

        Assert.Empty(File.ReadAllText(store.ExportPath!));
    }
}
