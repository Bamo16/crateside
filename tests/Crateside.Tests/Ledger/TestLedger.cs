using Crateside.Core;
using Crateside.Core.Ledger;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Ledger;

/// <summary>Ledgers for tests: fixture lines loaded into an in-memory store, or a copy of this machine's real ledger.</summary>
internal static class TestLedger
{
    private static readonly Lazy<string> Folder = new(MakeFolder);

    /// <summary>Whether crateside's own ledger exists on this machine.</summary>
    public static bool HasReal => File.Exists(new CratesidePaths().LedgerDatabase);

    /// <summary>The ledger the fixture lines in <paramref name="jsonl"/> make; empty when the file is absent.</summary>
    public static KeyLedger From(string jsonl)
    {
        using var store = Store(jsonl);

        return store.Read();
    }

    public static IReadOnlyDictionary<string, RunEvidence> LatestEvidence(string jsonl)
    {
        using var store = Store(jsonl);

        return store.LatestEvidence();
    }

    public static RunEvidence? EvidenceFor(string jsonl, string song)
    {
        using var store = Store(jsonl);

        return store.EvidenceFor(song);
    }

    /// <summary>An in-memory store holding the fixture lines of <paramref name="jsonl"/>, if given.</summary>
    public static LedgerStore Store(string? jsonl = null)
    {
        FakeTimeProvider time = new();
        LedgerStore store = new(LedgerStore.InMemory, time);

        if (jsonl is not null)
            RunLines.Load(store, time, jsonl);

        return store;
    }

    public static KeyLedger FromReal()
    {
        using var store = StoreReal();

        return store.Read();
    }

    public static IReadOnlyDictionary<string, RunEvidence> LatestEvidenceReal()
    {
        using var store = StoreReal();

        return store.LatestEvidence();
    }

    /// <summary>A store over its own snapshot of this machine's ledger, so the app running beside it is never touched and parallel tests never share a file (migrating takes a write lock).</summary>
    public static LedgerStore StoreReal()
    {
        if (!HasReal)
            throw new InvalidOperationException("No ledger.db.");

        var copy = Path.Combine(Folder.Value, Guid.NewGuid().ToString("n"), "ledger.db");

        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        SnapshotReal(copy);

        return new(copy, TimeProvider.System);
    }

    /// <summary>
    /// Writes a consistent snapshot of this machine's ledger to <paramref name="destination"/> through a read-only connection, so a running app's WAL is captured and the real file is never written.
    /// </summary>
    public static void SnapshotReal(string destination)
    {
        using var connection = new SqliteConnection(
            $"Data Source={new CratesidePaths().LedgerDatabase};Mode=ReadOnly"
        );

        connection.Open();

        using var command = connection.CreateCommand();

        command.CommandText = $"VACUUM INTO '{destination.Replace("'", "''")}'";
        command.ExecuteNonQuery();
    }

    private static string MakeFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"crateside-tests-ledger-{Guid.NewGuid():n}");

        Directory.CreateDirectory(folder);

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        };

        return folder;
    }
}
