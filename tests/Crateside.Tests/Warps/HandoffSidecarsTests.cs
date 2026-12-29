using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Beats;
using Crateside.Core.Orchestration.Handoff;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Warps;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Warps;

public sealed class HandoffSidecarsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly CratesidePaths _paths;
    private readonly WrittenWarps _written = new();
    private readonly TransientOrigins _origins = new();

    public HandoffSidecarsTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_root, "Staging"),
            LibraryFolder = Path.Combine(_root, "Library"),
        };
        Directory.CreateDirectory(Path.Combine(_root, "working"));
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_stem_lands_in_staging_with_its_sidecar_recorded_where_it_landed()
    {
        var working = Path.Combine(_root, "working", "Song (Vocal - Full).flac");
        await File.WriteAllBytesAsync(working, [1, 2, 3], TestContext.Current.CancellationToken);
        var writer = new SidecarWriter(
            SteadyHits.Decoder,
            SteadyHits.Detector(),
            _written,
            _origins
        );
        var plan = await writer.PrepareAutoWarpAsync(
            working,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );
        var prepared = new Dictionary<string, PreparedSidecar>
        {
            [working] = Assert.IsType<SidecarPlan.Ready>(plan).Sidecar,
        };
        var sidecars = new HandoffSidecars(
            _paths,
            writer,
            new BeatReader(new ProcessRunner()),
            Options.Create(new WarpOptions { AutoWarps = AutoWarps.OnTheGrid })
        );

        new HandoffRunner(_paths).Run(
            [working],
            moved: (from, to) => sidecars.Moved(prepared, from, to)
        );

        var staged = Path.Combine(_paths.StagingFolder, "Song (Vocal - Full).flac");
        Assert.True(AnalysisFile.Read($"{staged}.asd").IsDefaultClipSaved);
        Assert.True(_written.IsAutoWarp(staged));
        Assert.False(File.Exists($"{working}.asd"));
        Assert.Equal(
            "steady 1",
            _origins.Of(AnalysisFile.Read($"{staged}.asd").Audio.Transients, staged)?.Detector
        );
    }

    [Fact]
    public async Task A_carried_clip_start_stays_the_users_so_a_later_swap_carries_it_again()
    {
        var ct = TestContext.Current.CancellationToken;
        var working = Path.Combine(_root, "working", "Song (Vocal - Full).flac");
        await File.WriteAllBytesAsync(working, [1, 2, 3], ct);
        var writer = new SidecarWriter(
            SteadyHits.Decoder,
            SteadyHits.Detector(),
            _written,
            _origins
        );
        var plan = await writer.PrepareAutoWarpAsync(working, [], new(120, null, null), ct: ct);
        var prepared = new Dictionary<string, PreparedSidecar>
        {
            [working] = Assert.IsType<SidecarPlan.Ready>(plan).Sidecar with
            {
                CarriedClipStart = 8,
            },
        };
        var saved = new SavedWarps();
        var sidecars = new HandoffSidecars(
            _paths,
            writer,
            new BeatReader(new ProcessRunner()),
            Options.Create(new WarpOptions { AutoWarps = AutoWarps.OnTheGrid }),
            savedWarps: saved
        );

        new HandoffRunner(_paths).Run(
            [working],
            moved: (from, to) => sidecars.Moved(prepared, from, to)
        );

        var staged = Path.Combine(_paths.StagingFolder, "Song (Vocal - Full).flac");
        Assert.Equal(8, AnalysisFile.Read($"{staged}.asd").DefaultClip?.Start);
        var reader = new StemWarpReader(_written, _origins, new LiveAnalyses(), saved);
        var yours = Assert.IsType<WarpOwner.Yours>(reader.Read(staged).Owner);
        Assert.NotNull(yours.SavedOver?.AutoWarp);
        Assert.Equal(3, yours.SavedHere?.Edits.ClipStartBar);
    }

    [Fact]
    public async Task A_warp_lent_to_a_stem_is_not_overwritten_when_its_lender_is_gone()
    {
        var target = Path.Combine(_root, "working", "Song (Vocal - Full).flac");
        await File.WriteAllBytesAsync(target, [1, 2, 3], TestContext.Current.CancellationToken);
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
        }.Write($"{target}.asd");
        _written.RecordBorrowed(target, Path.Combine(_root, "gone", "Song.flac"));
        var before = await File.ReadAllBytesAsync(
            $"{target}.asd",
            TestContext.Current.CancellationToken
        );
        var writer = new SidecarWriter(
            SteadyHits.Decoder,
            SteadyHits.Detector(),
            _written,
            _origins
        );

        var plan = await writer.PrepareAutoWarpAsync(
            target,
            [],
            new(120, null, null),
            ct: TestContext.Current.CancellationToken
        );

        var refused = Assert.IsType<SidecarPlan.Refused>(plan);
        Assert.IsType<WarpOutcome.AlreadyWarped>(refused.Outcome);
        Assert.Equal(
            before,
            await File.ReadAllBytesAsync($"{target}.asd", TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task A_new_stem_takes_the_warp_a_sibling_holds_from_a_lender_that_is_gone()
    {
        var ct = TestContext.Current.CancellationToken;
        var sibling = Path.Combine(_root, "working", "Song (Instrumental - Clean).flac");
        var target = Path.Combine(_root, "working", "Song.flac");
        await File.WriteAllBytesAsync(sibling, [1, 2, 3], ct);
        await File.WriteAllBytesAsync(target, [1, 2, 3], ct);
        new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(new float[SteadyHits.Seconds * 44_100 * 2], 2, [], 3),
            Warp = new Warp { Markers = [new(0.1, 0), new(0.4, 1)] },
            Clip = new Clip
            {
                LoopStart = 0,
                LoopEnd = 1,
                LoopOn = false,
            },
            IsDefaultClipSaved = true,
        }.Write($"{sibling}.asd");
        _written.RecordBorrowed(sibling, Path.Combine(_root, "gone", "Song.flac"));
        var writer = new SidecarWriter(
            SteadyHits.Decoder,
            SteadyHits.Detector(),
            _written,
            _origins
        );

        var plan = await writer.PrepareBorrowAsync(target, [sibling], [], ct);

        var ready = Assert.IsType<SidecarPlan.Ready>(plan);
        Assert.Equal(sibling, ready.Sidecar.From);
    }

    [Fact]
    public void A_loan_whose_lender_is_gone_reads_as_the_users_warp()
    {
        var stem = Path.Combine(_root, "working", "Song (Instrumental - Clean).flac");
        File.WriteAllBytes(stem, [1, 2, 3]);
        new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(new float[88_200], 2, [], 3),
            Warp = new Warp { Markers = [new(0.1, 0), new(0.4, 1)] },
            IsDefaultClipSaved = true,
        }.Write($"{stem}.asd");
        _written.RecordBorrowed(stem, Path.Combine(_root, "gone", "Song.flac"));
        var reader = new StemWarpReader(_written, _origins, new LiveAnalyses());

        Assert.IsType<WarpOwner.Yours>(reader.Read(stem).Owner);
    }
}
