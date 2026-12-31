using Crateside.Core;
using Crateside.Core.KeyDetection;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Evidence;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Pairing;
using Crateside.Core.Tracks;
using Crateside.Core.WorkLists;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Orchestration.Evidence;

/// <summary>A verdict the rules made is made again when its evidence is re-read on a new detector build (#207).</summary>
public sealed class RulingAgainTests : IDisposable
{
    private const string TrackKey = "NSLYAT7sjAA";
    private const string Song = "rob dougan - furious angels";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeTimeProvider _time = new(
        DateTimeOffset.Parse("2026-12-01T12:00:00+00:00")
    );

    private readonly LedgerStore _store;
    private readonly WorkingSet _set;
    private readonly JobStore _jobs;
    private readonly RereadingDetectors _detectors = new();
    private readonly EvidenceDrainer _drainer;

    public RulingAgainTests()
    {
        _store = new LedgerStore(LedgerStore.InMemory, _time);
        _set = new WorkingSet(Path.Combine(_root, "working"));
        File.WriteAllText(Path.Combine(_set.Prepare(TrackKey), "source.flac"), "audio");
        _jobs = new JobStore(Path.Combine(_root, "jobs.json"));

        var sources = new SourceIndex(_set, Path.Combine(_root, "source-index.json"));
        var paths = new CratesidePaths
        {
            StagingFolder = Path.Combine(_root, "staging"),
            LibraryFolder = Path.Combine(_root, "library"),
        };

        _drainer = new EvidenceDrainer(
            _store,
            null!,
            new EvidenceRunner(_set, _detectors),
            new EvidenceSelector(_jobs, _set),
            new DetectorBackfill(_store, sources, _detectors, paths, _time),
            _jobs,
            new VerdictByRules(_store, _set, sources, new PageLookups(null!, _set, _store), _time)
        );
    }

    public void Dispose()
    {
        _store.Dispose();

        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_ruling_is_made_again_from_the_new_readings_and_recorded_as_a_new_run()
    {
        Decide(DecidedBy.Rules);
        _detectors.Fresh = Readings("C major", "new");

        await DrainAsync();

        var runs = Runs();
        Assert.Equal(2, runs.Count);
        Assert.Equal(DecidedBy.Rules, runs[^1].DecidedBy);
        Assert.Equal("C major", runs[^1].Key);
        Assert.Equal("A minor", runs[0].Key);
        Assert.Contains("\"ffmpeg_sha256\":\"new\"", _store.LatestRecord(Song)!.Evidence);
        Assert.False(LateReading.IsStamped(_store.LatestRecord(Song)!.Evidence!));
        Assert.Equal(["ruled again on the new detector build: A minor → C major"], Notes());
    }

    [Fact]
    public async Task A_ruling_the_new_readings_bear_out_is_recorded_again_and_says_so()
    {
        Decide(DecidedBy.Rules);
        _detectors.Fresh = Readings("A minor", "new");

        await DrainAsync();

        Assert.Equal(2, Runs().Count);
        Assert.Equal(["ruled again on the new detector build: A minor, unchanged"], Notes());
    }

    [Fact]
    public async Task A_ruling_the_new_readings_no_longer_settle_stands_and_says_so()
    {
        Decide(DecidedBy.Rules);
        _detectors.Fresh = Readings("C major", "new", madmom: "G major", edma: "E minor");

        await DrainAsync();

        Assert.Single(Runs());
        Assert.Equal("A minor", Runs()[0].Key);
        Assert.Equal(
            ["the rules no longer settle it on the new detector build; A minor stands"],
            Notes()
        );
    }

    [Theory]
    [InlineData(DecidedBy.Judge)]
    [InlineData(DecidedBy.Person)]
    public async Task A_verdict_the_rules_did_not_make_is_never_made_again(DecidedBy decidedBy)
    {
        Decide(decidedBy);
        _detectors.Fresh = Readings("C major", "new");

        await DrainAsync();

        Assert.Single(Runs());
        Assert.Contains("\"ffmpeg_sha256\":\"new\"", _store.LatestRecord(Song)!.Evidence);
        Assert.Empty(Notes());
    }

    [Fact]
    public void A_swapped_tracks_ruling_is_made_again_under_the_tracks_own_key()
    {
        const string upload = "-swappedUp1";
        var url = $"https://music.youtube.com/watch?v={upload}";
        var instructions = new TrackInstructionStore(_store);
        instructions.SetSourceUrl(TrackKey, url);
        Decide(DecidedBy.Rules, url);
        var rules = new VerdictByRules(
            _store,
            _set,
            new SourceIndex(_set, Path.Combine(_root, "source-index.json")),
            new PageLookups(null!, _set, _store),
            _time,
            instructions
        );

        Assert.Equal(TrackKey, rules.RuleAgain(Song)!.TrackKey);
    }

    [Fact]
    public async Task A_swapped_upload_that_is_a_track_of_its_own_is_ruled_again_under_its_own_key()
    {
        const string upload = "-swappedUp1";
        var url = $"https://music.youtube.com/watch?v={upload}";
        var instructions = new TrackInstructionStore(_store);
        instructions.SetSourceUrl(TrackKey, url);
        Decide(DecidedBy.Rules, url);
        using var tracks = new TracksService(new Listed(upload), new StageHub(), _time);
        await tracks.RefreshAsync(TestContext.Current.CancellationToken);
        var rules = new VerdictByRules(
            _store,
            _set,
            new SourceIndex(_set, Path.Combine(_root, "source-index.json")),
            new PageLookups(null!, _set, _store),
            _time,
            instructions,
            tracks
        );

        Assert.Equal(upload, rules.RuleAgain(Song)!.TrackKey);
    }

    private sealed class Listed(string trackKey) : ITracksReader
    {
        public Task<TracksView> ReadAsync(CancellationToken ct = default) =>
            Task.FromResult(
                new TracksView
                {
                    Rows = [new TrackRow { TrackKey = trackKey, Title = "Synthetic Song" }],
                }
            );
    }

    private async Task DrainAsync() =>
        await _drainer.DrainAsync(
            WorkListsView.Compose(
                [],
                new HashSet<string>(),
                new HashSet<string>(),
                new HashSet<string>(),
                new Dictionary<string, TrackInstruction>()
            ),
            TestContext.Current.CancellationToken
        );

    private void Decide(DecidedBy decidedBy, string? sourceUrl = null) =>
        _store.Record(
            new RunRecord
            {
                RecordedAt = DateTimeOffset.Parse("2026-11-20T00:00:00+00:00"),
                Song = Song,
                Artist = "Rob Dougan",
                Title = "Furious Angels",
                SourceUrl = sourceUrl ?? $"https://music.youtube.com/watch?v={TrackKey}",
                Confidence = KeyConfidence.Medium,
                DecidedBy = decidedBy,
                Center = new TonalCenter("A", DiatonicMode.Aeolian),
                Reasoning = "keydetect, madmom and Essentia name A minor.",
                Evidence = Readings("A minor", "old"),
            }
        );

    private List<LedgerRun> Runs() =>
        [.. _store.Read().Runs.Where(run => run.Song == Song).OrderBy(run => run.Timestamp)];

    private List<string?> Notes() =>
        [
            .. _jobs
                .History(TrackKey)
                .Where(update => update.Stage is JobStage.Verdict)
                .Select(update => update.Summary),
        ];

    private static string Readings(
        string keydetect,
        string sha256,
        string? madmom = null,
        string? edma = null
    ) =>
        $$$"""{"algorithms":{"ffmpeg_keydetect":{"key":"{{{keydetect}}}","r":0.9},"madmom":{"key":"{{{madmom ?? keydetect}}}"},"essentia_edma":{"key":"{{{edma ?? keydetect}}}"}},"key_lifts":[],"versions":{"ffmpeg_sha256":"{{{sha256}}}"}}""";

    private sealed class RereadingDetectors : IDetectorSet
    {
        public string Fresh { get; set; } = "{}";

        public Task<string?> KeydetectSha256Async(CancellationToken ct = default) =>
            Task.FromResult<string?>("new");

        public Task<EvidenceReading> ReadEvidenceAsync(
            string audioPath,
            CancellationToken ct = default
        ) => Task.FromResult<EvidenceReading>(new EvidenceReading.Read(Fresh));

        public Task<(KeyReading Madmom, KeyReading Edma)> ReadBackersAsync(
            string audioPath,
            RunWindow? window,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<KeyLiftReading> ReadKeyLiftsAsync(
            string audioPath,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<KeydetectReading> ReadKeydetectAsync(
            string audioPath,
            RunWindow? window,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<DetectionOutcome> DetectAsync(
            string audioPath,
            RunWindow? window,
            string evidencePath,
            CancellationToken ct = default
        ) => throw new NotSupportedException();
    }
}
