using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Staging;
using Crateside.Core.WorkLists;

namespace Crateside.Tests.Orchestration.Edits;

/// <summary>
/// After a swap a track's stems carry the upload they were cut from, not the playlist's key, so
/// everything that asks "what are this track's files" must look under both (#268).
/// </summary>
public sealed class SwappedTrackFilesTests : IDisposable
{
    private const string Playlist = "zZvHa6-d8mw";
    private const string CutFrom = "kvxwWnyc8R0";

    private static readonly PresetCatalog Catalog = PresetCatalogReader.Parse(
        """
        [
          {"id":"vocal_full","displayName":"Vocal - Full","category":"Vocals"},
          {"id":"instrumental_full","displayName":"Instrumental - Full","category":"Instrumentals"}
        ]
        """
    );

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly TrackInstructionStore _instructions;
    private readonly string _stem;

    public SwappedTrackFilesTests()
    {
        Directory.CreateDirectory(_root);
        _stem = Path.Combine(_root, "Song (Vocal - Full).flac");
        File.WriteAllText(_stem, "stem");
        _instructions = new TrackInstructionStore(_ledger);
        _instructions.SetSourceUrl(Playlist, $"https://music.youtube.com/watch?v={CutFrom}");
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void The_cut_from_keys_are_the_playlists_then_the_swapped_upload()
    {
        Assert.Equal([Playlist, CutFrom], _instructions.CutFromKeys(Playlist));
        Assert.Equal(["other"], _instructions.CutFromKeys("other"));
    }

    [Fact]
    public void A_swap_offer_finds_the_stems_cut_from_the_earlier_swapped_upload()
    {
        var offers = new SwapOffers(
            null!,
            null!,
            null!,
            new CratesidePaths(),
            new Keyed(CutFrom, _stem),
            null!,
            TimeProvider.System,
            instructions: _instructions
        );

        Assert.Equal([_stem], offers.StemsOf(Playlist));
    }

    [Fact]
    public void A_second_swap_removes_the_stems_cut_from_the_first_swapped_upload()
    {
        var swap = new TrackSwap(
            _ledger,
            _instructions,
            new WorkingSet(Path.Combine(_root, "working")),
            new Keyed(CutFrom, _stem),
            TimeProvider.System
        );

        var plan = swap.PlanFor(Playlist, "https://music.youtube.com/watch?v=NSLYAT7sjAA");

        Assert.Equal(_stem, Assert.Single(plan.Removing).Path);
    }

    [Fact]
    public void A_recut_sees_the_stems_cut_from_the_swapped_upload()
    {
        var recut = new StemRecut(
            _instructions,
            new WorkingSet(Path.Combine(_root, "working")),
            new Keyed(CutFrom, _stem),
            TimeProvider.System
        );

        var plan = recut.PlanFor(
            Playlist,
            new StemPlan { Presets = ["instrumental_full"] },
            Catalog
        );

        Assert.Null(plan.Refusal);
    }

    private sealed class Keyed(string key, string path) : IStagedFiles
    {
        public IReadOnlyList<StagedFile> Of(string trackKey) =>
            trackKey == key
                ? [new StagedFile { Path = path, FileName = Path.GetFileName(path) }]
                : [];
    }
}
