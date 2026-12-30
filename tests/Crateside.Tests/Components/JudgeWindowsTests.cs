using System.Net;
using Crateside.Components;
using Crateside.Core;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration;
using Crateside.Core.Playback;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crateside.Tests.Components;

public sealed class JudgeWindowsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private static readonly RunWindow Intro = new(0, 30, "Intro", WindowAsker.Judge)
    {
        Why = "Is it F#m or A?",
    };

    private static readonly RunWindow Outro = new(195, 235, "Outro", WindowAsker.Judge)
    {
        Why = "Does it close on A?",
    };

    private string Working => Path.Combine(_root, "working");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Each_window_lists_its_why_readings_and_a_play_button_on_the_mix()
    {
        var mix = Path.Combine(Working, "Zx3TrackA01", "Artist - Song.flac");
        Directory.CreateDirectory(Path.GetDirectoryName(mix)!);
        File.WriteAllBytes(mix, [1]);

        var html = await RenderAsync(Run(Intro, Outro));

        Assert.Contains("Judge's windows", html);
        Assert.Contains("In bold, the readings that name", html);
        Assert.Contains("Does it close on A?", html);
        Assert.Contains("3:15–3:55", html);
        Assert.Contains("aria-label=\"Play Intro\"", html);
        Assert.Matches("data-file=\"mix\" data-start=\"195\" data-end=\"235\"", html);
        Assert.Matches("class=\"named\"[^>]*>(<[^>]*>)*A major", html);
        Assert.Contains("never read it", html);
        Assert.DoesNotContain("not on disk", html);
    }

    [Fact]
    public async Task Without_the_mix_there_are_no_buttons_and_the_list_says_so()
    {
        var html = await RenderAsync(Run(Intro, Outro));

        Assert.DoesNotContain("data-play-window", html);
        Assert.Contains("The mix is not on disk any more", html);
    }

    [Fact]
    public void A_call_of_the_users_reads_the_whys_from_the_judges_run()
    {
        var copied = Run(Intro with { Why = null }, Outro with { Why = null });

        Assert.Null(copied.WhyOf(copied.Windows[0]));
        Assert.Equal(
            "Is it F#m or A?",
            (copied with { JudgeRun = Run(Intro, Outro) }).WhyOf(copied.Windows[0])
        );
    }

    [Theory]
    [InlineData(WindowAsker.Judge, WindowAsker.Judge, "2 judge's windows")]
    [InlineData(WindowAsker.User, WindowAsker.User, "2 windows of yours")]
    [InlineData(WindowAsker.User, WindowAsker.Judge, "2 windows")]
    public void The_count_says_who_asked(WindowAsker first, WindowAsker second, string said) =>
        Assert.Equal(
            said,
            JudgeText.Windows([Intro with { AskedBy = first }, Outro with { AskedBy = second }])
        );

    [Fact]
    public void Before_stems_the_axis_is_the_sources_length() =>
        Assert.Equal(238, new WarpGroup([], null) { SourceSeconds = 238 }.Seconds);

    [Fact]
    public async Task Before_a_verdict_the_key_row_stands_empty_and_there_are_no_chords()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<KeyLane>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?>
                        {
                            ["Run"] = null,
                            ["BeforeStems"] = true,
                            ["Seconds"] = 238.0,
                            ["From"] = 0.0,
                            ["To"] = 238.0,
                        }
                    )
                )
            ).ToHtmlString()
        );

        Assert.Contains("no key yet", html);
        Assert.DoesNotContain("Chords", html);
    }

    [Fact]
    public async Task Stems_without_a_warp_still_have_an_axis_and_play_the_windows_on_the_mix()
    {
        var mix = Path.Combine(Working, "Zx3TrackA01", "Artist - Song.flac");
        Directory.CreateDirectory(Path.GetDirectoryName(mix)!);
        File.WriteAllBytes(mix, [1]);
        var stem = Path.Combine(_root, "Staging", "Artist - Song (Vocal - Full).wav");
        Directory.CreateDirectory(Path.GetDirectoryName(stem)!);
        TestWav.Write(stem, 2, _ => 0);
        var samples = new[]
        {
            new TrackSample { Path = stem, Label = "Vocal - Full" },
        };

        var group = new StemWarpReader(
            new WrittenWarps(),
            new TransientOrigins(),
            new LiveAnalyses()
        ).GroupOf(
            new TrackRow
            {
                TrackKey = "Zx3TrackA01",
                Title = "Artist - Song",
                Samples = samples,
            }
        );
        var html = await RenderAsync(Run(Intro, Outro), samples);

        Assert.Null(group.Lender);
        Assert.Equal(2, group.Seconds, 3);
        Assert.Matches("data-file=\"mix\" data-start=\"195\" data-end=\"235\"", html);
        Assert.DoesNotContain("bars ", html);
    }

    private static RunEvidence Run(params RunWindow[] windows) =>
        new()
        {
            Timestamp = DateTimeOffset.UnixEpoch,
            Song = "artist - song",
            Center = new("A", DiatonicMode.Ionian),
            DecidedBy = DecidedBy.Judge,
            Windows = windows,
            Readings =
            [
                .. windows.Select(
                    (window, index) =>
                        new WindowReading(
                            window,
                            index is 0
                                ?
                                [
                                    new() { Name = "madmom", Key = "A major" },
                                    new() { Name = "keydetect", Key = "F# minor" },
                                ]
                                : [new() { Name = "madmom", Key = "A major" }],
                            null,
                            null
                        )
                ),
            ],
        };

    private async Task<string> RenderAsync(
        RunEvidence run,
        IReadOnlyList<TrackSample>? samples = null
    )
    {
        var paths = new CratesidePaths
        {
            WorkingFolder = Working,
            StagingFolder = Path.Combine(_root, "Staging"),
            LibraryFolder = Path.Combine(_root, "Library"),
        };
        var offsets = new SourceOffsetStore();
        var written = new WrittenWarps();
        await using var services = new ServiceCollection()
            .AddSingleton(
                new PlayableFiles(
                    new SourceIndex(
                        new WorkingSet(paths),
                        Path.Combine(_root, "source-index.json")
                    ),
                    paths,
                    offsets
                )
            )
            .AddSingleton(
                new RowWarpPlans(
                    new StemWarpReader(written, new TransientOrigins(), new LiveAnalyses()),
                    null!,
                    offsets,
                    paths
                )
            )
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<JudgeWindows>(
                ParameterView.FromDictionary(
                    new Dictionary<string, object?>
                    {
                        ["Run"] = run,
                        ["Row"] = new TrackRow
                        {
                            TrackKey = "Zx3TrackA01",
                            Title = "Artist - Song",
                            Samples = samples ?? [],
                        },
                    }
                )
            );

            return WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
