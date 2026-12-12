using AbleKit.Tags;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Library;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Library;

public sealed class SourcelessSongsTests : IDisposable
{
    private readonly string _library = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    public SourcelessSongsTests() => Directory.CreateDirectory(_library);

    public void Dispose()
    {
        if (Directory.Exists(_library))
            Directory.Delete(_library, recursive: true);
    }

    private string Tagged(string name, string? comment)
    {
        var path = Path.Combine(_library, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);
        file.Tag.Comment = comment;
        file.Save();

        return path;
    }

    private const string OldComment =
        "stemforge/0.1.0.0 | model: BuiltinPreset:vocal_full | date: 2026-05-29";

    [Fact]
    public void A_stemforge_file_with_no_source_is_found_under_its_name_without_the_preset()
    {
        Tagged("Song (Instrumental - Full).flac", OldComment);
        Tagged("Song (Vocal - Full).flac", OldComment);

        var found = SourcelessSongs.Scan(_library);

        var song = Assert.Single(found);
        Assert.Equal("name:Song", song.Key);
        Assert.Equal(2, song.Value.Count);
    }

    [Fact]
    public void A_file_with_a_source_is_not_sourceless()
    {
        Tagged(
            "Sourced (Instrumental - Full).flac",
            $"{OldComment} | source: https://www.youtube.com/watch?v=aaaaaaaaaaa"
        );

        Assert.Empty(SourcelessSongs.Scan(_library));
    }

    [Fact]
    public void A_file_with_no_stemforge_tags_is_a_sourceless_song_named_by_its_file()
    {
        Tagged("Ludwig Göransson - The Mandalorian.flac", null);

        var song = Assert.Single(SourcelessSongs.Scan(_library));

        Assert.Equal("name:Ludwig Göransson - The Mandalorian", song.Key);
        Assert.Single(song.Value);
    }

    [Fact]
    public void A_file_with_no_stemforge_tags_gets_a_row_found_by_its_name_that_claims_nothing()
    {
        Tagged("Ludwig Göransson - The Mandalorian.flac", null);

        var row = Assert.Single(
            TracksView
                .Compose(
                    EmptyView(),
                    TestLedger.From(Path.Combine(_library, "none.jsonl")),
                    [],
                    SourcelessSongs.Scan(_library),
                    _library,
                    new JobStore(new CratesidePaths()),
                    new Dictionary<string, TrackInstruction>()
                )
                .Rows
        );

        Assert.Equal("name:Ludwig Göransson - The Mandalorian", row.TrackKey);
        Assert.Equal("Ludwig Göransson - The Mandalorian", row.Title);
        Assert.Null(row.Verdict);
        Assert.False(row.HasUpload);
        Assert.Same(row, Assert.Single(new[] { row }.Search("goransson mandalorian").Rows));
    }

    [Fact]
    public void A_sourceless_key_can_never_be_a_video_id()
    {
        Assert.True(SourcelessSongs.IsKey(SourcelessSongs.KeyOf("Song (Vocal - Full).flac")));
        Assert.False(SourcelessSongs.IsKey("dQw4w9WgXcQ"));
        Assert.False(SourcelessSongs.IsKey("-_-_-_-_-_-"));
    }

    [Fact]
    public void A_sourceless_song_gets_a_library_only_row_that_cannot_be_queued()
    {
        Tagged("Song (Instrumental - Full).flac", OldComment);

        var row = Assert.Single(
            TracksView
                .Compose(
                    EmptyView(),
                    TestLedger.From(Path.Combine(_library, "none.jsonl")),
                    [],
                    SourcelessSongs.Scan(_library),
                    _library,
                    new JobStore(new CratesidePaths()),
                    new Dictionary<string, TrackInstruction>()
                )
                .Rows
        );

        Assert.Equal("name:Song", row.TrackKey);
        Assert.Equal("Song", row.Title);
        Assert.True(row.IsLibraryOnly);
        Assert.False(row.HasUpload);
        Assert.Empty(row.Facts.Uploads);
        Assert.False(row.Facts is { IsLibraryOnly: true, HasVerdict: false, HasUpload: true });
        Assert.Equal(TrackState.Done, row.State);
    }

    private static WorkListsView EmptyView() =>
        WorkListsView.Compose(
            [],
            new HashSet<string>(),
            new HashSet<string>(),
            new HashSet<string>(),
            new Dictionary<string, TrackInstruction>()
        );

    [Fact]
    public void Every_song_the_library_reader_returns_has_a_track_row_in_the_real_library()
    {
        var paths = RealPaths.Create();

        Assert.SkipUnless(Directory.Exists(paths.LibraryFolder), "no library on this machine");
        Assert.SkipUnless(Directory.Exists(paths.AbletonIndex), "no Ableton index");
        Assert.SkipUnless(TestLedger.HasReal, "No ledger on this machine.");

        using var store = TestLedger.StoreReal();
        var ledger = store.Read();
        var options = Options.Create(paths);
        var songs = new LibraryKeyReader(
            store,
            new TrackInstructionStore(store),
            options,
            new FileIndexReader(paths.AbletonIndex),
            new FolderInfoReader(),
            new WarpTempoReader()
        )
            .Read()
            .Songs;

        var withRows = ProcessedTracks
            .Scan(ledger, [paths.LibraryFolder])
            .StemsByTrackKey.Keys.Select(key => ledger.SongFor(key) ?? key)
            .Concat(SourcelessSongs.Scan(paths.LibraryFolder).Keys)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Empty(songs.Where(song => !withRows.Contains(song.Song)).Select(song => song.Song));
    }

    [Fact]
    public void The_search_the_API_serves_finds_the_tagless_Mandalorian_file_in_the_real_library()
    {
        var paths = RealPaths.Create();

        Assert.SkipUnless(Directory.Exists(paths.LibraryFolder), "no library on this machine");

        var sourceless = SourcelessSongs.Scan(paths.LibraryFolder);

        Assert.SkipUnless(
            sourceless.Keys.Any(key => key.Contains("Mandalorian", StringComparison.Ordinal)),
            "no Mandalorian file without tags in this library"
        );

        var found = TracksView
            .Compose(
                EmptyView(),
                TestLedger.FromReal(),
                [],
                sourceless,
                paths.LibraryFolder,
                new JobStore(new CratesidePaths()),
                new Dictionary<string, TrackInstruction>()
            )
            .Rows.Search("Mandalorian");

        Assert.Contains(
            found.Rows,
            row => row.TrackKey.Contains("Mandalorian", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Every_sourceless_song_in_the_real_library_gets_a_row()
    {
        var paths = RealPaths.Create();

        Assert.SkipUnless(Directory.Exists(paths.LibraryFolder), "no library on this machine");

        var sourceless = SourcelessSongs.Scan(paths.LibraryFolder);

        Assert.SkipWhen(sourceless.Count is 0, "no sourceless songs in this library");

        var rows = TracksView
            .Compose(
                EmptyView(),
                TestLedger.FromReal(),
                [],
                sourceless,
                paths.LibraryFolder,
                new JobStore(new CratesidePaths()),
                new Dictionary<string, TrackInstruction>()
            )
            .Rows;

        Assert.Equal(
            [.. sourceless.Keys.Order()],
            [.. rows.Where(row => !row.HasUpload).Select(row => row.TrackKey).Order()]
        );
    }
}
