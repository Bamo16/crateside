using Crateside.Components.Pages;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Orchestration.Verdict;
using Crateside.Core.Playlist;
using Crateside.Core.Quota;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;
using Crateside.Core.WorkLists;
using Crateside.Tests.Playlist;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.HtmlRendering;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;

namespace Crateside.Tests.Components;

/// <summary>
/// A page's first draw waits on none of its slow reads: each read here never finishes, over an empty
/// data folder, and the page is drawn all the same.
/// </summary>
public sealed class FirstDrawTests : IDisposable
{
    private const string Track = "dQw4w9WgXcQ";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly ManualResetEventSlim _release = new();

    public void Dispose()
    {
        _release.Set();

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        // The ledger's database may still be held by its pool; the temp folder is cleared in its own time.
        catch (IOException) { }
    }

    [Fact]
    public async Task The_dashboard_draws_its_heading_before_anything_is_counted()
    {
        var html = await DrawAsync<Dashboard>(new HeldTracks(rows: null));

        Assert.Contains("Dashboard</h2>", html);
        Assert.Contains("Reading the library…", html);
        Assert.DoesNotContain("songs filed", html);
    }

    [Fact]
    public async Task Settings_draws_before_the_tracks_below_premium_are_counted()
    {
        var html = await DrawAsync<Settings>(new HeldTracks(rows: null));

        Assert.Contains("YouTube audio", html);
        Assert.Contains("Counting…", html);
    }

    [Fact]
    public async Task Settings_draws_the_playlist_and_the_channel_while_the_tracks_are_rebuilt()
    {
        var release = new TaskCompletionSource();
        var youTube = new FakeYouTube { Released = release.Task };

        // The rows are never read, and the channel is not answered until the count is drawn.
        await DrawAsync<Settings>(
            new HeldTracks(rows: null),
            playlist: youTube,
            then: async html =>
            {
                await Drawn(html, "in the playlist are done");
                Assert.DoesNotContain(FakeYouTube.Channel, await html());

                release.SetResult();
                await Drawn(html, FakeYouTube.Channel);
            }
        );
    }

    private static async Task Drawn(Func<Task<string>> html, string text)
    {
        for (var tries = 0; tries < 1000; tries++)
        {
            if ((await html()).Contains(text))
                return;

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail($"Never drawn: {text}");
    }

    [Fact]
    public async Task Track_details_draws_its_heading_before_the_first_rows()
    {
        var html = await DrawAsync<Song>(new HeldTracks(rows: null), Track);

        Assert.Contains("Track details</h1>", html);
        Assert.Contains("Reading tracks", html);
    }

    [Fact]
    public async Task Track_details_draws_the_track_from_the_rows_held_while_newer_ones_are_read()
    {
        var html = await DrawAsync<Song>(
            new HeldTracks([new TrackRow { TrackKey = Track, Title = "Synthetic Song" }]),
            Track
        );

        Assert.Contains("Synthetic Song</h1>", html);
    }

    [Fact]
    public async Task The_page_of_an_upload_a_track_was_swapped_to_goes_to_the_track()
    {
        const string upload = "-swappedUp1";
        var address = new Address();

        await DrawAsync<Song>(
            new HeldTracks([new TrackRow { TrackKey = Track, Title = "Synthetic Song" }]),
            upload,
            address,
            instructions =>
                instructions.SetSourceUrl(Track, $"https://music.youtube.com/watch?v={upload}")
        );

        Assert.Equal($"song/{Track}", address.Went);
    }

    private async Task<string> DrawAsync<TPage>(
        HeldTracks tracks,
        string? trackKey = null,
        Address? address = null,
        Action<TrackInstructionStore>? state = null,
        FakeYouTube? playlist = null,
        Func<Func<Task<string>>, Task>? then = null
    )
        where TPage : IComponent
    {
        Directory.CreateDirectory(_root);

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging();
        services.AddCrateside();
        services.Configure<CratesidePaths>(paths => paths.DataRoot = _root);
        // What the app takes from its configuration (AddCratesideConfiguration).
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<CratesidePaths>>().Value);
        services.AddSingleton<JudgeSettingsStore>();
        services.AddSingleton<WarpSettingsStore>();
        services.AddSingleton<CollectionSettingsStore>();
        services.AddSingleton<TempoTagSettingsStore>();
        services.AddSingleton<IClaudeInstall, ClaudeOnPath>();

        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var service = new TracksService(tracks, new StageHub(), time);

        if (tracks.HasRows)
        {
            await service.RefreshAsync(TestContext.Current.CancellationToken);
            time.Advance(TimeSpan.FromMinutes(5));
        }

        services.AddSingleton(service);
        services.AddSingleton<IQuotaReader>(new NeverQuota());
        services.AddSingleton<IDashboardReader>(new NeverDashboard());
        services.AddSingleton<IPremiumViewReader>(new Api.CannedPremium());
        services.AddSingleton<IPremiumUpgrades>(new NeverUpgrades(_release));
        // A scan asks for the presets, so a page that counts the playlist needs an answer to them.
        services.AddSingleton(
            new PresetCatalogReader(playlist is null ? new NeverProcess() : new NoPresets())
        );
        services.AddSingleton<IJSRuntime>(new NoJs());
        services.AddSingleton<NavigationManager>(address ?? new Address());

        if (playlist is not null)
        {
            // A watched playlist with consent to remove from it, read without the network.
            services.Configure<PlaylistOptions>(options =>
            {
                options.ApiKey = "key";
                options.Offline = true;
                options.PlaylistId = "PLsynthetic0123456789";
                options.ClientId = "id";
                options.ClientSecret = "secret";
            });
            services.AddSingleton<Google.Apis.Http.IHttpClientFactory>(playlist);
        }

        await using var provider = services.BuildServiceProvider();

        if (playlist is not null)
            await provider
                .GetRequiredService<ProtectedTokenStore>()
                .StoreAsync("crateside", FakeYouTube.Token());

        provider.GetRequiredService<Crateside.Core.Ledger.LedgerStore>().Start();
        state?.Invoke(provider.GetRequiredService<TrackInstructionStore>());
        await using var renderer = new Prerenderer(
            provider,
            provider.GetRequiredService<ILoggerFactory>(),
            interactive: then is not null
        );

        var parameters = trackKey is null
            ? ParameterView.Empty
            : ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(Song.TrackKey)] = trackKey }
            );

        HtmlRootComponent page = default;
        var first = await renderer
            .Dispatcher.InvokeAsync(async () =>
            {
                page = renderer.BeginRenderingComponent(typeof(TPage), parameters);

                // What a server waits for before it sends the page: every task the first draw waits on.
                await page.QuiescenceTask;

                return page.ToHtmlString();
            })
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        if (then is not null)
            await then(() => renderer.Dispatcher.InvokeAsync(() => page.ToHtmlString()));

        return first;
    }

    /// <summary>
    /// The server's prerender: a page's interactive render mode draws the page itself, once. When
    /// interactive, what runs after a render runs too, as it does on a circuit.
    /// </summary>
    private sealed class Prerenderer(
        IServiceProvider services,
        ILoggerFactory loggers,
        bool interactive
    ) : StaticHtmlRenderer(services, loggers)
    {
#pragma warning disable BL0006 // The batch is only passed on.
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) =>
            interactive ? Task.CompletedTask : base.UpdateDisplayAsync(renderBatch);
#pragma warning restore BL0006

        protected override IComponent ResolveComponentForRenderMode(
            Type componentType,
            int? parentComponentId,
            IComponentActivator componentActivator,
            IComponentRenderMode renderMode
        ) => componentActivator.CreateInstance(componentType);
    }

    /// <summary>Answers the first read with the rows given, if any, and no read after it.</summary>
    private sealed class HeldTracks(IReadOnlyList<TrackRow>? rows) : ITracksReader
    {
        private int _reads;

        public bool HasRows => rows is not null;

        public Task<TracksView> ReadAsync(CancellationToken ct = default) =>
            rows is not null && Interlocked.Increment(ref _reads) == 1
                ? Task.FromResult(new TracksView { Rows = rows })
                : new TaskCompletionSource<TracksView>().Task;
    }

    private sealed class NeverQuota : IQuotaReader
    {
        public Task<QuotaSnapshot> ReadAsync(CancellationToken ct = default) =>
            new TaskCompletionSource<QuotaSnapshot>().Task;
    }

    private sealed class NeverDashboard : IDashboardReader
    {
        public DashboardReading? Last => null;

        public Task<DashboardReading> ReadAsync(bool reread = false) =>
            new TaskCompletionSource<DashboardReading>().Task;
    }

    private sealed class NeverUpgrades(ManualResetEventSlim release) : IPremiumUpgrades
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public PremiumUpgradeView Read()
        {
            release.Wait();

            return new() { Available = true };
        }

        public PremiumUpgradeView Start(string? trackKey = null) => Read();

        public PremiumUpgradeView Stop() => Read();

        public PremiumUpgradeView Retry() => Read();
    }

    private sealed class NeverProcess : IProcessRunner
    {
        public Task<ProcessOutcome> RunAsync(
            ProcessRequest request,
            CancellationToken ct = default
        ) => new TaskCompletionSource<ProcessOutcome>().Task;
    }

    private sealed class NoPresets : IProcessRunner
    {
        public Task<ProcessOutcome> RunAsync(
            ProcessRequest request,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = 0,
                    StandardOutput = "[]",
                    StandardError = "",
                }
            );
    }

    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            new(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args
#pragma warning disable BL0016 // A fake runtime, not a caller of one.
        ) => InvokeAsync<TValue>(identifier, args);
#pragma warning restore BL0016
    }

    private sealed class Address : NavigationManager
    {
        public Address() => Initialize("http://localhost/", "http://localhost/");

        public string? Went { get; private set; }

        protected override void NavigateToCore(string uri, NavigationOptions options) => Went = uri;
    }
}
