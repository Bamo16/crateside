using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Beats;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Handoff;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Staging;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Crateside.Tests.Warps;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Orchestration.Edits;

/// <summary>A hand warp carried by a swap reaches the stems cut from the new upload (#268).</summary>
public sealed class SwapCarriesWarpTests : IDisposable
{
    private const string Playlist = "dQw4w9WgXcQ";
    private const string NewKey = "kvxwWnyc8R0";
    private const int NewFrames = SteadyHits.Seconds * 44_100;

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();
    private readonly CratesidePaths _paths;
    private readonly WrittenWarps _written = new();
    private readonly KeptWarps _kept;

    public SwapCarriesWarpTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_root, "Staging"),
            LibraryFolder = Path.Combine(_root, "Library"),
            DataRoot = Path.Combine(_root, "data"),
        };
        Directory.CreateDirectory(_paths.StagingFolder);
        Directory.CreateDirectory(Path.Combine(_root, "working"));
        _kept = new KeptWarps(_paths, _written);
    }

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task The_carried_warp_is_lent_to_a_stem_of_another_length()
    {
        Swap(cutFrom: Playlist);

        await AssertLentAsync();
    }

    [Fact]
    public async Task A_second_swap_carries_the_warp_from_the_first_swapped_uploads_stems()
    {
        const string first = "NSLYAT7sjAA";
        new TrackInstructionStore(_ledger).SetSourceUrl(
            Playlist,
            $"https://music.youtube.com/watch?v={first}"
        );
        Swap(cutFrom: first);

        await AssertLentAsync();
    }

    [Fact]
    public void A_clip_start_waits_for_the_new_auto_warp_when_the_markers_are_not_carried()
    {
        var carries = new SwapCarryStore();

        Swap(
            cutFrom: Playlist,
            new CarryPlan(CarryKind.Nothing, 43.785, [], [], "The warp is not carried."),
            carries
        );

        Assert.True(carries.Of(NewKey)!.ClipStartPending);
    }

    private void Swap(string cutFrom, CarryPlan? plan = null, SwapCarryStore? carries = null)
    {
        var old = Stem(_paths.StagingFolder, cutFrom);
        new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(new float[88_200], 2, [], 3),
            Warp = new Warp { Markers = [new(0.1, 0), new(0.4, 1)] },
            Clip = new Clip
            {
                LoopStart = 0,
                LoopEnd = 1,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        }.Write($"{old}.asd");

        var instructions = new TrackInstructionStore(_ledger);
        var staged = new Cut(cutFrom, old);
        var offers = new SwapOffers(
            null!,
            null!,
            null!,
            _paths,
            staged,
            null!,
            TimeProvider.System,
            instructions: instructions
        );
        offers.Put(
            new SwapOffer(
                Playlist,
                NewKey,
                $"https://music.youtube.com/watch?v={NewKey}",
                "new.flac",
                "mix.flac",
                new OffsetReading
                {
                    Verdict = OffsetVerdict.Aligned,
                    SampleRate = 44_100,
                    WindowSeconds = 1,
                },
                plan
                    ?? new CarryPlan(
                        CarryKind.HandWarp,
                        null,
                        [new(0.375, 0), new(0.675, 1)],
                        [],
                        null
                    ),
                default!,
                default
            )
            {
                Frames = NewFrames,
            }
        );

        var outcome = new TrackSwap(
            _ledger,
            instructions,
            new WorkingSet(Path.Combine(_root, "working")),
            staged,
            TimeProvider.System,
            keptWarps: _kept,
            offers: offers,
            carries: carries
        ).Apply(Playlist, $"https://music.youtube.com/watch?v={NewKey}", carry: true);

        Assert.Null(outcome.Problem);
    }

    private async Task AssertLentAsync()
    {
        var target = Stem(Path.Combine(_root, "working"), NewKey);
        var sidecars = new HandoffSidecars(
            _paths,
            new SidecarWriter(
                SteadyHits.Decoder,
                SteadyHits.Detector(),
                _written,
                new TransientOrigins()
            ),
            new BeatReader(new ProcessRunner()),
            Options.Create(new WarpOptions { LendAutomatically = true }),
            _kept
        );

        var prepared = await sidecars.PrepareAsync([target], TestContext.Current.CancellationToken);

        var sidecar = Assert.Single(prepared).Value;
        sidecars.Moved(prepared, target, target);
        Assert.Equal(
            [0.375, 0.675],
            AnalysisFile.Read($"{target}.asd").Warp.Markers.Select(marker => marker.Seconds)
        );
    }

    private static string Stem(string folder, string uploadKey)
    {
        var path = Path.Combine(folder, "Song (Drums).flac");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);

        file.Tag.Comment =
            "stemforge/0.2.1.1 | preset: Drums | date: 2026-09-23 | "
            + $"source: https://www.youtube.com/watch?v={uploadKey}";
        file.Save();

        return path;
    }

    private sealed class Cut(string key, string path) : IStagedFiles
    {
        public IReadOnlyList<StagedFile> Of(string trackKey) =>
            trackKey == key && File.Exists(path)
                ? [new StagedFile { Path = path, FileName = Path.GetFileName(path) }]
                : [];
    }
}
