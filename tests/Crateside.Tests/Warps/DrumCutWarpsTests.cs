using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Warps;
using Crateside.Core.Watching;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Warps;

public sealed class DrumCutWarpsTests : IDisposable
{
    private const int Frames = 4_410;
    private const string Upload = "https://www.youtube.com/watch?v=abcdefghijk";
    private const string Split = "MDX23C-DrumSep-aufr33-jarredou";

    private static readonly DateTimeOffset FirstLook = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Transient[] LiveFound = [new(500, 1), new(3_000, 0.3f)];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly CratesidePaths _paths;
    private readonly WrittenWarps _written = new();
    private readonly string _folder;

    public DrumCutWarpsTests()
    {
        _paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_root, "Staging"),
            LibraryFolder = Path.Combine(_root, "Library"),
            KeptWarpGuides = Path.Combine(_root, "Drums"),
            DrumCutsFile = Path.Combine(_root, "drum-cuts.json"),
        };
        _folder = Path.Combine(_paths.KeptWarpGuides, "DrumSep", "Song");
        Directory.CreateDirectory(_paths.StagingFolder);
        Directory.CreateDirectory(_paths.LibraryFolder);
        Directory.CreateDirectory(_folder);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("Kick", 14)]
    [InlineData("Snare", 19)]
    [InlineData("Hh", 44)]
    [InlineData("Toms", 1)]
    [InlineData("Ride", 1)]
    [InlineData("Crash", 1)]
    public void A_cut_Live_has_just_analyzed_takes_the_instrumentals_clip_and_warp(
        string part,
        int color
    )
    {
        var instrumental = Instrumental(_paths.LibraryFolder);
        var cut = Cut(part);
        var cuts = Cuts();
        cuts.WarpNew();
        Analyzed(cut);

        var result = Assert.Single(cuts.WarpNew());

        Assert.Equal(new DrumCutOutcome.Warped(instrumental, 2), result.Outcome);
        var written = AnalysisFile.Read($"{cut}.asd");
        var lender = AnalysisFile.Read($"{instrumental}.asd");
        Assert.True(written.IsDefaultClipSaved);
        Assert.Equal(lender.Warp.Markers, written.Warp.Markers);
        Assert.Equal(
            lender.Clip with
            {
                SampleVolume = 1,
                Color = written.Clip.Color,
            },
            written.Clip
        );
        Assert.Equal(color, written.Clip.Color.Index);
        Assert.Equal(LiveFound, written.Audio.Transients);
        Assert.Equal(instrumental, _written.BorrowedFrom(cut));
        Assert.Equal([cut], _written.LentTo(instrumental));
        Assert.Empty(cuts.WarpNew());
    }

    [Fact]
    public void A_cut_holding_a_saved_warp_of_its_own_is_left_as_it_is()
    {
        Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        Analyzed(cut, saved: true);
        var before = File.ReadAllBytes($"{cut}.asd");

        var result = Assert.Single(Cuts().WarpAll(dryRun: false));

        Assert.IsType<DrumCutOutcome.Left>(result.Outcome);
        Assert.Equal(before, File.ReadAllBytes($"{cut}.asd"));
    }

    [Fact]
    public void A_warp_saved_in_Live_over_the_one_crateside_wrote_is_kept()
    {
        var instrumental = Instrumental(_paths.StagingFolder);
        var cut = Cut("Kick");
        Analyzed(cut);
        var cuts = Cuts();
        cuts.WarpAll(dryRun: false);
        Analyzed(cut, saved: true);
        var saved = File.ReadAllBytes($"{cut}.asd");
        Save(instrumental, second: 0.6);

        cuts.WarpAll(dryRun: false);

        Assert.Equal(saved, File.ReadAllBytes($"{cut}.asd"));
    }

    [Fact]
    public void A_warp_saved_on_the_clock_tick_crateside_wrote_on_is_kept()
    {
        var instrumental = Instrumental(_paths.StagingFolder);
        var cut = Cut("Kick");
        Analyzed(cut);
        var cuts = Cuts();
        cuts.WarpAll(dryRun: false);
        var sidecar = $"{cut}.asd";
        var tick = File.GetLastWriteTimeUtc(sidecar) + WrittenWarps.Backdate;
        var length = new FileInfo(sidecar).Length;
        Analyzed(cut, saved: true);
        File.SetLastWriteTimeUtc(sidecar, tick);
        Assert.Equal(length, new FileInfo(sidecar).Length);
        var saved = File.ReadAllBytes(sidecar);
        Save(instrumental, second: 0.6);

        cuts.WarpAll(dryRun: false);

        Assert.Equal(saved, File.ReadAllBytes(sidecar));
    }

    [Fact]
    public void A_cut_follows_a_warp_saved_again_on_a_staged_instrumental()
    {
        var instrumental = Instrumental(_paths.StagingFolder);
        var cut = Cut("Kick");
        var cuts = Cuts();
        cuts.WarpNew();
        Analyzed(cut);
        cuts.WarpNew();
        Save(instrumental, second: 0.6);

        var result = Assert.Single(cuts.WarpNew());

        Assert.IsType<DrumCutOutcome.Warped>(result.Outcome);
        Assert.Equal(0.6, AnalysisFile.Read($"{cut}.asd").Warp.Markers[1].Seconds);
        Assert.Empty(cuts.WarpNew());
    }

    [Fact]
    public async Task A_save_from_the_warp_view_is_written_to_a_cut_again_with_Lives_transients()
    {
        var instrumental = Instrumental(_paths.LibraryFolder);
        var cut = Cut("Snare");
        Analyzed(cut);
        Cuts().WarpAll(dryRun: false);
        Save(instrumental, second: 0.6);
        var writer = new SidecarWriter(
            new CutDecoder(),
            SteadyHits.Detector(),
            _written,
            new TransientOrigins()
        );

        await writer.ReplaceAsync(cut, [instrumental], [], TestContext.Current.CancellationToken);

        var rewritten = AnalysisFile.Read($"{cut}.asd");
        Assert.Equal(0.6, rewritten.Warp.Markers[1].Seconds);
        Assert.Equal(LiveFound, rewritten.Audio.Transients);
        Assert.Equal(19, rewritten.Clip.Color.Index);
        Assert.Equal(instrumental, _written.BorrowedFrom(cut));
    }

    [Fact]
    public void A_cut_of_a_filed_track_does_not_follow_a_save_in_Live_as_its_stems_do_not()
    {
        var instrumental = Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        var cuts = Cuts();
        cuts.WarpNew();
        Analyzed(cut);
        cuts.WarpNew();
        var written = File.ReadAllBytes($"{cut}.asd");
        Save(instrumental, second: 0.6);

        Assert.Empty(cuts.WarpNew());
        Assert.Equal(written, File.ReadAllBytes($"{cut}.asd"));
    }

    [Fact]
    public void A_cut_as_long_as_the_song_but_not_as_its_drum_stem_is_left()
    {
        Instrumental(_paths.LibraryFolder);
        var guide = Stem(_paths.KeptWarpGuides, "Song (Drums).flac", "Drums - htdemucs_ft");
        SetFrames(guide, Frames - 100);
        var cut = Cut("Kick");
        Analyzed(cut);

        var result = Assert.Single(Cuts().WarpAll(dryRun: false));

        var left = Assert.IsType<DrumCutOutcome.Left>(result.Outcome);
        Assert.Contains("Song (Drums).flac", left.Why);
        Assert.False(AnalysisFile.Read($"{cut}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public void A_cut_not_as_long_as_the_instrumental_is_left()
    {
        var instrumental = Instrumental(_paths.LibraryFolder);
        Save(instrumental, second: 0.4, frames: Frames + 1);
        var cut = Cut("Kick");
        Analyzed(cut);

        var result = Assert.Single(Cuts().WarpAll(dryRun: false));

        Assert.Contains("frames", Assert.IsType<DrumCutOutcome.Left>(result.Outcome).Why);
        Assert.False(AnalysisFile.Read($"{cut}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public void A_file_whose_tags_name_no_upload_is_left()
    {
        Instrumental(_paths.LibraryFolder);
        var cut = Path.Combine(_folder, "Song (Drums) (Kick).flac");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), cut);
        Analyzed(cut);

        var result = Assert.Single(Cuts().WarpAll(dryRun: false));

        Assert.IsType<DrumCutOutcome.Left>(result.Outcome);
        Assert.False(AnalysisFile.Read($"{cut}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public void Sidecars_from_before_crateside_first_looked_wait_until_asked_for()
    {
        Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        Analyzed(cut);
        File.SetLastWriteTimeUtc($"{cut}.asd", FirstLook.UtcDateTime.AddDays(-1));
        var before = File.ReadAllBytes($"{cut}.asd");
        var cuts = Cuts();

        Assert.Empty(cuts.WarpNew());
        Assert.IsType<DrumCutOutcome.Warped>(Assert.Single(cuts.WarpAll(dryRun: true)).Outcome);
        Assert.Equal(before, File.ReadAllBytes($"{cut}.asd"));

        cuts.WarpAll(dryRun: false);

        Assert.True(AnalysisFile.Read($"{cut}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public void A_sidecar_Live_holds_is_written_once_it_lets_go()
    {
        Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        var cuts = Cuts();
        cuts.WarpNew();
        Analyzed(cut);

        using (File.Open($"{cut}.asd", FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.IsType<DrumCutOutcome.Left>(Assert.Single(cuts.WarpNew()).Outcome);

        Assert.IsType<DrumCutOutcome.Warped>(Assert.Single(cuts.WarpNew()).Outcome);
    }

    [Fact]
    public void A_cut_is_written_once_the_instrumental_is_warped()
    {
        var cut = Cut("Kick");
        var cuts = Cuts();
        cuts.WarpNew();
        Analyzed(cut);
        Assert.IsType<DrumCutOutcome.Left>(Assert.Single(cuts.WarpNew()).Outcome);
        Assert.Empty(cuts.WarpNew());

        Instrumental(_paths.LibraryFolder);

        Assert.IsType<DrumCutOutcome.Warped>(Assert.Single(cuts.WarpNew()).Outcome);
    }

    [Fact]
    public void Nothing_is_written_while_lending_is_off()
    {
        Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        var cuts = Cuts(lend: false);
        cuts.WarpNew();
        Analyzed(cut);

        Assert.Empty(cuts.WarpNew());
        Assert.False(AnalysisFile.Read($"{cut}.asd").IsDefaultClipSaved);
    }

    [Fact]
    public void A_missing_folder_is_nothing_to_do()
    {
        Directory.Delete(Path.Combine(_paths.KeptWarpGuides, "DrumSep"), recursive: true);

        Assert.Empty(Cuts().WarpNew());
        Assert.Empty(Cuts().WarpAll(dryRun: false));
    }

    [Fact]
    public async Task A_cut_is_written_while_the_worker_is_still_lending()
    {
        var ct = TestContext.Current.CancellationToken;
        Instrumental(_paths.LibraryFolder);
        var cut = Cut("Kick");
        Stem(_paths.StagingFolder, "Other (Instrumental - Full).flac", "Instrumental - Full");
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                Args =
                [
                    $"--Paths:DataRoot={_root}",
                    $"--Paths:KeptWarpGuides={_paths.KeptWarpGuides}",
                    $"--Paths:DrumCutsFile={_paths.DrumCutsFile}",
                    "--Warps:LendAutomatically=true",
                ],
            }
        );
        builder.AddCratesideConfiguration();
        builder.Services.AddCrateside();
        var decoder = new NeverDecodes();
        builder.Services.AddSingleton<IAudioDecoder>(decoder);
        await using var app = builder.Build();
        var worker = ActivatorUtilities.CreateInstance<WarpWorker>(app.Services);
        await worker.StartAsync(ct);

        try
        {
            await decoder.Asked.Task.WaitAsync(Patience, ct);
            await Until(() => File.Exists(_paths.DrumCutsFile), ct);
            Analyzed(cut);
            app.Services.GetRequiredService<FileChanges>().Notify();

            await Until(
                () => app.Services.GetRequiredService<WrittenWarps>().IsCratesides(cut),
                ct
            );
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static async Task Until(Func<bool> done, CancellationToken ct)
    {
        var give = DateTime.UtcNow + Patience;

        while (!done())
        {
            Assert.True(DateTime.UtcNow < give, "it did not happen in time");
            await Task.Delay(20, ct);
        }
    }

    /// <summary>Holds whoever asks until they give up, as a long pass of lending does.</summary>
    private sealed class NeverDecodes : IAudioDecoder
    {
        public TaskCompletionSource Asked { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<DecodedAudio?> DecodeAsync(string path, CancellationToken ct = default)
        {
            Asked.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);

            return null;
        }
    }

    private DrumCutWarps Cuts(bool lend = true) =>
        new(
            _paths,
            new SidecarWriter(
                SteadyHits.Decoder,
                SteadyHits.Detector(),
                _written,
                new TransientOrigins()
            ),
            _written,
            Options.Create(new WarpOptions { LendAutomatically = lend }),
            new FakeTimeProvider(FirstLook)
        );

    private string Cut(string part) => Stem(_folder, $"Song (Drums) ({part}).flac", Split);

    private static string Instrumental(string root)
    {
        var path = Stem(root, "Song (Instrumental - Full).flac", "Instrumental - Full");
        Save(path, second: 0.4);

        return path;
    }

    private static string Stem(string root, string name, string preset)
    {
        var path = Path.Combine(root, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);
        file.Tag.Comment = $"stemforge/0.7.0.0 | preset: {preset} | source: {Upload}";
        file.Save();

        return path;
    }

    private static void Save(string path, double second, int frames = Frames) =>
        new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(
                new float[frames * 2],
                2,
                [],
                new FileInfo(path).Length
            ),
            Warp = new Warp { Markers = [new(0.1, 0), new(second, 1)] },
            Clip = new Clip
            {
                LoopStart = 0,
                LoopEnd = 1,
                LoopOn = false,
                SampleVolume = 0.5f,
            },
            IsDefaultClipSaved = true,
        }.Write($"{path}.asd");

    /// <summary>The sidecar Live writes on first sight of a file, or with a clip the user then saved.</summary>
    private static void Analyzed(string path, bool saved = false) =>
        new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(
                new float[Frames * 2],
                2,
                LiveFound,
                new FileInfo(path).Length
            ),
            Warp = new Warp { Markers = [new(0, 0), new(0.2, 1)] },
            Clip = new Clip { LoopEnd = 1, LoopOn = false },
            IsDefaultClipSaved = saved,
        }.Write($"{path}.asd");

    private sealed class CutDecoder : IAudioDecoder
    {
        public Task<DecodedAudio?> DecodeAsync(string path, CancellationToken ct = default) =>
            Task.FromResult<DecodedAudio?>(new DecodedAudio(new float[Frames * 2], 2, 44_100));
    }

    /// <summary>Changes the total samples a FLAC's STREAMINFO states.</summary>
    private static void SetFrames(string path, int frames)
    {
        var bytes = File.ReadAllBytes(path);
        // "fLaC", a 4-byte block header, then 14 bytes before the low 32 bits of the count.
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(22), frames);
        File.WriteAllBytes(path, bytes);
    }
}
