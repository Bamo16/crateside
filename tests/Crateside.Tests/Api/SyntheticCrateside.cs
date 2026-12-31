using System.Text.Json;
using AbleKit.Analysis;
using AbleKit.Tags;
using Crateside.Api;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Art;
using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Loudness;
using Crateside.Core.Marks;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Playback;
using Crateside.Core.Staging;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Crateside.Tests.Loudness;
using Crateside.Tests.Tracks;
using Crateside.Tests.Warps;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Api;

/// <summary>The API in process, over a temporary folder of synthetic state: one judged track with a warped stem, one waiting, one filed.</summary>
internal sealed class SyntheticCrateside : IAsyncDisposable
{
    public const string Judged = "Zx3TrackA01";
    public const string Waiting = "Zx3TrackB02";
    public const string Filed = "Zx3TrackC03";
    public const string Song = "the examples - synthetic song";

    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-10-01T12:00:00+00:00");

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private WebApplication? _app;
    private TracksService? _tracks;

    public HttpClient Client { get; private set; } = null!;

    public string Instrumental =>
        Path.Combine(_root, "Staging", "Synthetic Song (Instrumental - Full).flac");

    public string WorkingFolder => Path.Combine(_root, "working");

    public string Library => Path.Combine(_root, "Library");

    public string WarpBackups => Path.Combine(_root, "warp-backups");

    public FakeEbur128 Ebur128 { get; } = new(_ => -7.5);

    public FakeTimeProvider Time { get; } = new(At);

    public RejudgeQueue Rejudges { get; private set; } = null!;

    public LedgerStore Ledger { get; private set; } = null!;

    public ActionLog Actions { get; private set; } = null!;
    public TrackDetailsReader Details { get; private set; } = null!;

    public TrackMarkStore Marks { get; private set; } = null!;

    public MeasuringExclusionStore Exclusions { get; private set; } = null!;

    public TrackInstructionStore Instructions { get; private set; } = null!;

    public RecordingBarRuns BarRuns { get; } = new();

    /// <summary>Runs between a warp save's plan and its write, where Live could save a sidecar over.</summary>
    public Action? AfterWarpPlanned { get; set; }

    /// <summary>The judged track's samples; a test adds stems to it before asking the API about them.</summary>
    public List<TrackSample> JudgedSamples { get; }

    private SyntheticCrateside() =>
        JudgedSamples = [
            new TrackSample
            {
                Path = Instrumental,
                Label = "Instrumental - Full",
                AbletonKey = "F#m",
                HasDefaultClip = true,
            },
        ];

    public static async Task<SyntheticCrateside> StartAsync()
    {
        var crateside = new SyntheticCrateside();
        await crateside.StartAppAsync();

        return crateside;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        _tracks?.Dispose();

        if (_app is not null)
            await _app.DisposeAsync();

        Directory.Delete(_root, recursive: true);
    }

    public const string TheoryTab =
        "https://www.hooktheory.com/theorytab/view/the-examples/synthetic-song";

    /// <summary>The cited TheoryTab, and a cover's the judge passed over.</summary>
    private static readonly IReadOnlyList<SiteLookup> Lookups =
    [
        new(
            "Hooktheory",
            LookupStatus.Found,
            [
                new FetchedPage
                {
                    Site = "Hooktheory",
                    Url = TheoryTab,
                    Keys = [new PageKey("F# minor", "Verse", 126)],
                    Tab = new HooktheoryTab
                    {
                        Contributors = ["one", "two"],
                        Sections =
                        [
                            new TabSection("Verse", "i VI III VII", 100, 50)
                            {
                                Keys = [new TabKey(1, "F# minor")],
                                SyncStart = 0.1,
                                SyncEnd = 0.3,
                            },
                        ],
                        Coverage = 0.2,
                    },
                },
                new FetchedPage
                {
                    Site = "Hooktheory",
                    Url = "https://www.hooktheory.com/theorytab/view/a-cover-band/synthetic-song",
                    Keys = [new PageKey("G minor", "Chorus", 120)],
                },
            ]
        ),
        new("Musicnotes", LookupStatus.NotFound, []),
    ];

    private sealed class NoSourcePages : ISourcePages
    {
        public Task<IReadOnlyList<SiteLookup>> FetchAsync(
            string artist,
            string title,
            CancellationToken ct = default
        ) => Task.FromResult<IReadOnlyList<SiteLookup>>([]);
    }

    private async Task StartAppAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Instrumental)!);
        Directory.CreateDirectory(WarpBackups);

        var time = Time;
        var ledger = Ledger = new LedgerStore(LedgerStore.InMemory, time);
        ledger.Record(
            new RunRecord
            {
                RecordedAt = At,
                Song = Song,
                Artist = "The Examples",
                Title = "Synthetic Song",
                SourceUrl = $"https://music.youtube.com/watch?v={Judged}",
                Confidence = KeyConfidence.High,
                Center = new TonalCenter("F#", DiatonicMode.Aeolian),
                Sources =
                [
                    new RunSource
                    {
                        Url = TheoryTab,
                        Kind = SourceKind.Authoritative,
                        StatesKey = "F# minor",
                    },
                ],
                Lookups = JsonSerializer.Serialize(
                    Lookups,
                    SiteLookupJsonContext.Default.IReadOnlyListSiteLookup
                ),
            }
        );
        ledger.Read().TryGetLatestByTrackKey(Judged, out var verdict);

        var written = new WrittenWarps();
        File.WriteAllBytes(Instrumental, [1, 2, 3]);
        Sidecar().Write($"{Instrumental}.asd");
        written.RecordAutoWarp(
            Instrumental,
            new WrittenAutoWarp(
                120,
                119.998,
                0.5,
                0,
                0.5,
                new ReadDownbeat(1.5, 0.317, 4),
                AutoWarpBar.UnsureDownbeat,
                AutoWarpGrid.DownbeatSureAt
            )
        );
        File.WriteAllBytes(
            Path.Combine(WarpBackups, $"2026-10-01 115900 {Path.GetFileName(Instrumental)}.asd"),
            [1]
        );
        File.WriteAllBytes(
            Path.Combine(
                WarpBackups,
                $"2026-10-01 115900 Other {Path.GetFileName(Instrumental)}.asd"
            ),
            [1]
        );

        var jobs = new JobStore(Path.Combine(_root, "jobs.jsonl"), time);
        jobs.Record(Judged, JobStage.Download, JobStatus.Running);
        jobs.Record(Judged, JobStage.Download, JobStatus.Succeeded);
        jobs.Record(Waiting, JobStage.Download, JobStatus.Queued);

        var genres = new GenreStore(ledger);
        genres.Hear(Judged, new GenreHearing(["synthwave"], null), At);

        var familiarity = new FamiliarityStore(ledger);
        familiarity.Measure(Song, new FamiliarityReading(1_200, 50_000, "Q42"), At, 1);

        var marks = new TrackMarkStore(ledger);
        marks.Set(Song, TrackMark.OddBars, marked: true);

        var exclusions = new MeasuringExclusionStore(ledger);
        exclusions.AddStretch(
            Song,
            new MeasuringStretch
            {
                StartSeconds = 6.5,
                EndSeconds = 9.5,
                Typed = "3–4",
                Reason = "Slows down and turns to chaos",
            }
        );

        var names = new ResolvedNameStore(Path.Combine(_root, "names.json"));
        names.Save(
            Waiting,
            new ResolvedName
            {
                DisplayTitle = "The Examples - Another Song",
                BaseName = "The Examples - Another Song",
            }
        );

        TracksView view = new()
        {
            Rows =
            [
                new TrackRow
                {
                    TrackKey = Judged,
                    Title = "The Examples - Synthetic Song",
                    Verdict = verdict,
                    Familiarity = familiarity.Read()[Song],
                    Marks = marks.Of(Song),
                    Samples = JudgedSamples,
                },
                new TrackRow { TrackKey = Waiting, Title = "The Examples - Another Song" },
                new TrackRow
                {
                    TrackKey = Filed,
                    Title = "The Examples - Filed Song",
                    Samples =
                    [
                        new TrackSample
                        {
                            Path = Path.Combine(_root, "Library", "Filed Song (Vocal - Full).flac"),
                            Label = "Vocal - Full",
                            IsInLibrary = true,
                        },
                    ],
                },
            ],
            ReadAt = At,
        };

        // The judged row carries the ledger's latest verdict, so a call recorded through the API shows.
        TracksView Current() =>
            ledger.Read().TryGetLatestByTrackKey(Judged, out var latest)
                ? view with
                {
                    Rows =
                    [
                        view.Rows[0] with
                        {
                            Verdict = latest,
                            Samples = [.. JudgedSamples],
                        },
                        .. view.Rows.Skip(1),
                    ],
                }
                : view;

        _tracks = new TracksService(new TracksReads(Current), new StageHub(), time);

        var details = Details = new TrackDetailsReader(
            _tracks,
            ledger,
            jobs,
            new StageNotes(Path.Combine(_root, "stage-notes.jsonl"), time),
            new StemDetailsReader(
                new StemWarpReader(written, new TransientOrigins(), new LiveAnalyses()),
                written,
                new RetypedWarps(),
                new SidecarBackups(WarpBackups, time),
                new FolderInfoReader(),
                new FileIndexReader(Path.Combine(_root, "no-index"))
            ),
            new FiledRecordsReader(
                genres,
                familiarity,
                marks,
                exclusions,
                names,
                new TrackInstructionStore(ledger)
            ),
            new PageChoiceStore(ledger)
        );

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Production }
        );
        builder.WebHost.UseTestServer();
        builder.Services.AddCratesideApi();
        builder.Services.AddSingleton(_tracks);
        builder.Services.AddSingleton(details);
        builder.Services.AddSingleton<IStagesReader>(new CannedStages());
        builder.Services.AddSingleton<IPremiumViewReader>(new CannedPremium());
        builder.Services.AddSingleton<IPremiumUpgrades>(new CannedUpgrades());
        Rejudges = new RejudgeQueue(Path.Combine(_root, "rejudge.json"));
        Actions = new ActionLog(Path.Combine(_root, "actions.jsonl"), time);
        builder.Services.AddSingleton<IRejudgeRequests>(
            new RejudgeRequests(
                ledger,
                Rejudges,
                BarRuns,
                new StemWarpReader(written, new TransientOrigins(), new LiveAnalyses()),
                jobs,
                Actions,
                Options.Create(new JudgeOptions()),
                time
            )
        );
        Marks = marks;
        builder.Services.AddSingleton<ITrackMarkRequests>(new TrackMarkRequests(marks, Actions));
        var pageStore = new PageChoiceStore(ledger);
        var sourcePages = new NoSourcePages();
        var workingSet = new WorkingSet(Path.Combine(_root, "working"));
        var pageLookups = new PageLookups(sourcePages, workingSet, ledger, choices: pageStore);
        builder.Services.AddSingleton<IPageRequests>(
            new PageRequests(
                ledger,
                new PageChoices(
                    ledger,
                    pageStore,
                    sourcePages,
                    pageLookups,
                    new VerdictByRules(
                        ledger,
                        workingSet,
                        new SourceIndex(workingSet, Path.Combine(_root, "source-index.json")),
                        pageLookups,
                        time
                    ),
                    jobs,
                    time
                ),
                new StageSignals(new DrainControl(), new VerdictControl()),
                Actions,
                time
            )
        );
        builder.Services.AddSingleton(
            new KeyCalls(
                new PersonsKey(
                    ledger,
                    workingSet,
                    new SourceIndex(workingSet, Path.Combine(_root, "source-index.json")),
                    pageLookups,
                    jobs,
                    time
                ),
                _tracks,
                new StageSignals(new DrainControl(), new VerdictControl()),
                Actions
            )
        );
        Instructions = new TrackInstructionStore(ledger);
        builder.Services.AddSingleton<ITrackRenameRequests>(
            new TrackRenameRequests(
                new TrackRename(
                    Instructions,
                    new StagedOfJudged(Instrumental),
                    new FolderInfoWriter(),
                    new CratesidePaths
                    {
                        StagingFolder = Path.Combine(_root, "Staging"),
                        LibraryFolder = Path.Combine(_root, "Library"),
                    }
                ),
                Actions
            )
        );
        var backups = new SidecarBackups(WarpBackups, time);
        var warpEditor = new WarpEditor(
            written,
            new SavedWarps(),
            backups,
            new WarpActions(
                new SidecarWriter(
                    SteadyHits.Decoder,
                    SteadyHits.Detector(),
                    written,
                    new TransientOrigins()
                ),
                written,
                new LiveAnalyses(),
                backups,
                time
            ),
            time
        );
        var rowWarpPlans = new RowWarpPlans(
            new StemWarpReader(written, new TransientOrigins(), new LiveAnalyses()),
            warpEditor,
            new Crateside.Core.SourceOffsets.SourceOffsetStore(),
            new CratesidePaths()
        );
        var warpRequests = new TrackWarpRequests(
            rowWarpPlans,
            warpEditor,
            _ => AfterWarpPlanned?.Invoke()
        );
        builder.Services.AddSingleton(
            new DrumCutWarps(
                new CratesidePaths
                {
                    KeptWarpGuides = Path.Combine(_root, "Drums"),
                    DrumCutsFile = Path.Combine(_root, "drum-cuts.json"),
                },
                new SidecarWriter(
                    SteadyHits.Decoder,
                    SteadyHits.Detector(),
                    written,
                    new TransientOrigins()
                ),
                written,
                Microsoft.Extensions.Options.Options.Create(new WarpOptions()),
                time
            )
        );
        builder.Services.AddSingleton<ITrackWarpRequests>(warpRequests);
        builder.Services.AddSingleton<IClipStartTrueUps>(
            new ClipStartTrueUps(rowWarpPlans, warpRequests)
        );
        var exclusionsReader = new MeasuringExclusionsReader(_tracks, exclusions);
        Exclusions = exclusions;
        builder.Services.AddSingleton(exclusionsReader);
        builder.Services.AddSingleton<IMeasuringExclusionRequests>(
            new MeasuringExclusionRequests(
                exclusions,
                exclusionsReader,
                new StemWarpReader(written, new TransientOrigins(), new LiveAnalyses()),
                Actions
            )
        );
        builder.Services.AddSingleton(
            new CoverArt(
                new ProcessRunner(),
                new CratesidePaths { ArtFolder = Path.Combine(_root, "art") }
            )
        );
        var sources = new SourceIndex(
            new WorkingSet(new CratesidePaths { WorkingFolder = WorkingFolder }),
            Path.Combine(_root, "source-index.json")
        );
        builder.Services.AddSingleton(sources);
        builder.Services.AddSingleton(new LoudnessReader(Ebur128));
        builder.Services.AddSingleton(
            new PlayableFiles(
                sources,
                new CratesidePaths
                {
                    StagingFolder = Path.Combine(_root, "Staging"),
                    LibraryFolder = Path.Combine(_root, "Library"),
                },
                new Crateside.Core.SourceOffsets.SourceOffsetStore()
            )
        );

        _app = builder.Build();
        _app.UseCratesideApiBindingErrors();
        _app.MapCratesideApi();
        _app.MapCoverArt();
        _app.MapAudio();
        await _app.StartAsync(TestContext.Current.CancellationToken);

        Client = _app.GetTestClient();
    }

    /// <summary>Ten seconds, with a saved clip and Warp on: markers at 120 BPM from half a second in, four bars looped.</summary>
    private static AnalysisFile Sidecar() =>
        new()
        {
            Audio = AudioAnalysis.FromSamples(
                [.. Enumerable.Repeat(0.5f, 44_100 * 2 * 10)],
                2,
                [],
                3
            ),
            Warp = new Warp { Markers = [new(0.5, 0), new(2.5, 4), new(2.515625, 4.03125)] },
            Clip = new Clip
            {
                LoopStart = 0,
                LoopEnd = 16,
                OutMarker = 16,
                LoopOn = true,
            },
            IsDefaultClipSaved = true,
        };
}

/// <summary>Takes the runs the API starts and keeps them, so a test can read what the judge would have been given.</summary>
internal sealed class RecordingBarRuns : IBarRuns
{
    public List<(WorkOrder Order, JudgeDirection Direction)> Started { get; } = [];

    public bool Busy { get; set; }

    public string? AudioFor(TrackRow row) => "audio.flac";

    public bool TryStart(WorkOrder order, JudgeDirection direction)
    {
        if (Busy)
            return false;

        Started.Add((order, direction));

        return true;
    }
}

/// <summary>Staging holds one stem, the judged track's.</summary>
internal sealed class StagedOfJudged(string path) : IStagedFiles
{
    public IReadOnlyList<StagedFile> Of(string trackKey) =>
        trackKey == SyntheticCrateside.Judged
            ? [new StagedFile { Path = path, FileName = Path.GetFileName(path) }]
            : [];
}

/// <summary>Stands in for the stages reader, which needs the whole queue to build.</summary>
internal sealed class CannedPremium : IPremiumViewReader
{
    private PremiumView _view = new()
    {
        Audio = PremiumAudio.Premium,
        DownloadsPaused = true,
        Reason = SessionOutcome.NotSignedIn,
        PausedSince = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        LastCheckedAt = new DateTimeOffset(2026, 1, 1, 0, 15, 0, TimeSpan.Zero),
        WaitingDownloads = 3,
    };

    public Task<PremiumView> ReadAsync(CancellationToken ct = default) => Task.FromResult(_view);

    public Task<PremiumView> CheckAsync(CancellationToken ct = default) => Task.FromResult(_view);

    public Task<PremiumView> ChooseAsync(PremiumAudio audio, CancellationToken ct = default) =>
        Task.FromResult(
            _view = new()
            {
                Audio = audio,
                DownloadsPaused = false,
                WaitingDownloads = 0,
            }
        );
}

internal sealed class CannedUpgrades : IPremiumUpgrades
{
    public PremiumUpgradeView Retry() => Read();

    private readonly List<UpgradeItem> _items = [];

    public bool DownloadsPaused { get; init; }

    public event Action? Changed;

    public PremiumUpgradeView? Held => Read();

    public PremiumUpgradeView Read() =>
        new()
        {
            Available = true,
            Below =
            [
                new BelowPremiumTrack
                {
                    TrackKey = SyntheticCrateside.Judged,
                    SourceVideoId = SyntheticCrateside.Judged,
                    Title = "The Examples - Synthetic Song",
                    Files = 3,
                    Passes = 3,
                    EstimateSeconds = 360,
                },
            ],
            Tracks = [.. _items],
            DownloadsPaused = DownloadsPaused,
        };

    public PremiumUpgradeView Start(string? trackKey = null)
    {
        _items.Add(
            new UpgradeItem
            {
                VideoId = trackKey ?? SyntheticCrateside.Judged,
                TrackKey = trackKey ?? SyntheticCrateside.Judged,
                Title = "The Examples - Synthetic Song",
            }
        );
        Changed?.Invoke();

        return Read();
    }

    public PremiumUpgradeView Stop()
    {
        _items.Clear();

        return Read();
    }
}

internal sealed class CannedStages : IStagesReader
{
    public Task<StagesView> ReadAsync(CancellationToken ct) =>
        Task.FromResult(
            new StagesView
            {
                Stages =
                [
                    new StageView
                    {
                        Stage = JobStage.Separation,
                        State = StageState.Idle,
                        Running = [],
                        Waiting =
                        [
                            new StageTrack
                            {
                                VideoId = "aaaaaaaaaaa",
                                Title = "Done already",
                                Picked = false,
                                Reason = SkipCause.AlreadyDone,
                            },
                        ],
                    },
                ],
            }
        );
}
