using Crateside.Core;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Staging;
using Crateside.Core.Warps;

namespace Crateside.Tests.Orchestration.Edits;

/// <summary>A swap's measurement lives in <see cref="SwapOffers"/>, not in the page that asked (#268).</summary>
public sealed class SwapOffersTests : IDisposable
{
    private const string Track = "zZvHa6-d8mw";
    private const string Url = "https://music.youtube.com/watch?v=kvxwWnyc8R0";
    private const string Key = "kvxwWnyc8R0";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly CratesidePaths _paths;
    private readonly GatedDownloads _processes = new();
    private readonly SwapOffers _offers;

    public SwapOffersTests()
    {
        _paths = new CratesidePaths { SwapCandidatesFolder = Path.Combine(_root, "swap") };
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "mix.flac"), "mix");

        _offers = new SwapOffers(
            new DownloadRunner(_processes),
            new NoiseDecoder(),
            new Locator(Path.Combine(_root, "mix.flac")),
            _paths,
            new NoStaged(),
            null!,
            TimeProvider.System
        );
    }

    public void Dispose()
    {
        _processes.Release();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Measuring_runs_on_its_own_and_leaves_the_offer_waiting()
    {
        var run = _offers.BeginMeasure(Track, Key, Url);

        await _processes.Started;

        Assert.Equal(Url, _offers.MeasuringUrl(Track));
        Assert.Equal(SwapPhase.Downloading, _offers.PhaseOf(Track));

        _processes.Release();
        var offer = await run;

        Assert.NotNull(offer);
        Assert.Same(offer, _offers.Of(Track));
        Assert.Null(_offers.MeasuringUrl(Track));
        Assert.Null(_offers.PhaseOf(Track));
        Assert.True(File.Exists(offer.NewFilePath));
    }

    [Fact]
    public async Task The_same_url_asked_again_keeps_the_measurement_and_the_result()
    {
        var run = _offers.BeginMeasure(Track, Key, Url);
        await _processes.Started;

        // A second view of the track opens the editor while it is measuring.
        _ = _offers.BeginMeasure(Track, Key, Url);

        Assert.Equal(Url, _offers.MeasuringUrl(Track));
        Assert.Equal(1, _processes.Runs);

        _processes.Release();
        var offer = await run;

        // And once it is held, asking again must not delete the download.
        await _offers.BeginMeasure(Track, Key, Url);

        Assert.Same(offer, _offers.Of(Track));
        Assert.True(File.Exists(offer!.NewFilePath));
        Assert.Equal(1, _processes.Runs);
    }

    [Fact]
    public async Task A_different_url_replaces_the_offer_and_removes_its_download()
    {
        _processes.Release();
        var first = await _offers.BeginMeasure(Track, Key, Url);

        await _offers.BeginMeasure(Track, "other000000", "https://youtu.be/other000000");

        Assert.False(File.Exists(first!.NewFilePath));
        Assert.Equal("other000000", _offers.Of(Track)?.NewTrackKey);
    }

    [Fact]
    public async Task Discard_stops_a_download_under_way_and_removes_its_folder()
    {
        var run = _offers.BeginMeasure(Track, Key, Url);
        await _processes.Started;

        _offers.Discard(Track);

        Assert.Null(await run);
        Assert.True(_processes.WasCancelled);
        Assert.Null(_offers.MeasuringUrl(Track));
        Assert.Null(_offers.Of(Track));
        Assert.False(Directory.Exists(Path.Combine(_paths.SwapCandidatesFolder, Key)));
    }

    private sealed class NoStaged : IStagedFiles
    {
        public IReadOnlyList<StagedFile> Of(string trackKey) => [];
    }

    private sealed class Locator(string path) : ISourceLocator
    {
        public string? PathOf(string trackKey) => path;

        public IReadOnlyDictionary<string, string>? Snapshot() => null;
    }

    private sealed class NoiseDecoder : IAudioDecoder
    {
        public Task<DecodedAudio?> DecodeAsync(string path, CancellationToken ct = default)
        {
            var random = new Random(7);
            var samples = new float[8_000 * 3];

            for (var i = 0; i < samples.Length; i++)
                samples[i] = (float)(random.NextDouble() - 0.5);

            return Task.FromResult<DecodedAudio?>(new DecodedAudio(samples, 1, 8_000));
        }
    }

    /// <summary>A download that waits until released, or until it is cancelled.</summary>
    private sealed class GatedDownloads : IProcessRunner
    {
        private readonly TaskCompletionSource _started = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        private readonly TaskCompletionSource _gate = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public Task Started => _started.Task;

        public int Runs { get; private set; }

        public bool WasCancelled { get; private set; }

        public void Release() => _gate.TrySetResult();

        public async Task<ProcessOutcome> RunAsync(
            ProcessRequest request,
            CancellationToken ct = default
        )
        {
            Runs++;
            _started.TrySetResult();

            try
            {
                await _gate.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;

                throw;
            }

            var into = request.Arguments[request.Arguments.ToList().IndexOf("--output") + 1];
            var file = Path.Combine(into, "new.flac");
            File.WriteAllText(file, "new");

            return new ProcessOutcome
            {
                ExitCode = 0,
                StandardOutput = System.Text.Json.JsonSerializer.Serialize(
                    new[] { new { succeeded = true, path = file } }
                ),
                StandardError = string.Empty,
            };
        }
    }
}
