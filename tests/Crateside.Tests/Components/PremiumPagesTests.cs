using AbleKit.Sets;
using Crateside.Components;
using Crateside.Core.Ableton;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Tracks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crateside.Tests.Components;

/// <summary>The download pause and the Settings rows, in the handoff's words (ADR 0128).</summary>
public sealed class PremiumPagesTests
{
    [Theory]
    [InlineData(SessionOutcome.NotSignedIn, "is not signed in to YouTube. Sign in again there.")]
    [InlineData(SessionOutcome.AccountNotPremium, "that account has no Premium.")]
    [InlineData(SessionOutcome.CookiesUnreadable, "cannot be read. Fix the cookie source")]
    [InlineData(SessionOutcome.NoCookieSource, "StemForge has no browser to read your sign-in")]
    [InlineData(SessionOutcome.Undetermined, "Update StemForge; until then")]
    public async Task The_pause_is_said_with_its_reason_and_what_waits(
        SessionOutcome reason,
        string words
    )
    {
        var html = await RenderAsync<DownloadNotice>(new Reader(Paused(reason, waiting: 4)));

        Assert.Contains("YouTube downloads are paused.", html);
        Assert.Contains(words, html);
        Assert.Contains("4 downloads waiting", html);
        Assert.Contains("everything else goes on", html);
        Assert.Contains("Use the best audio on offer instead. Undo it in Settings.", html);
    }

    [Fact]
    public async Task With_nothing_waiting_it_says_so_and_a_check_with_no_answer_is_told_apart()
    {
        var paused = Paused(SessionOutcome.NotSignedIn, waiting: 0) with
        {
            UnansweredAt = DateTimeOffset.UnixEpoch.AddHours(1),
        };

        var html = await RenderAsync<DownloadNotice>(new Reader(paused));

        Assert.Contains("No downloads waiting", html);
        Assert.Contains("no answer", html);
    }

    [Fact]
    public async Task Nothing_is_drawn_while_downloads_run()
    {
        var html = await RenderAsync<DownloadNotice>(new Reader(Running(PremiumAudio.Premium)));

        Assert.DoesNotContain("download-notice", html);
    }

    [Fact]
    public async Task Settings_counts_the_tracks_below_without_a_press()
    {
        var html = await RenderAsync<PremiumRows>(new Reader(Running(PremiumAudio.Premium)));

        Assert.Contains("YouTube audio", html);
        Assert.Contains("about 6 min on the GPU", html);
        Assert.Contains("Get premium audio", html);
    }

    [Fact]
    public async Task Non_premium_draws_no_row_for_the_tracks()
    {
        var html = await RenderAsync<PremiumRows>(new Reader(Running(PremiumAudio.NonPremium)));

        Assert.DoesNotContain("Tracks below premium", html);
    }

    [Fact]
    public async Task One_track_below_says_its_format_and_offers_premium_audio()
    {
        var row = new TrackRow
        {
            TrackKey = Api.SyntheticCrateside.Judged,
            Title = "The Examples - Synthetic Song",
            Samples =
            [
                new TrackSample
                {
                    Label = "Vocal - Full",
                    IsPremium = false,
                    FormatId = "140",
                },
                new TrackSample
                {
                    Label = "Instrumental - Full",
                    IsPremium = false,
                    FormatId = "140",
                },
            ],
        };
        await using var services = new ServiceCollection()
            .AddSingleton<IPremiumUpgrades>(new Api.CannedUpgrades())
            .AddSingleton<ISetLinks>(new NoSets())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<PremiumTrack>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { [nameof(PremiumTrack.Row)] = row }
                    )
                )
            ).ToHtmlString()
        );

        Assert.Contains("2 files are below premium: format 140.", html);
        Assert.Contains("Get premium audio", html);
    }

    [Fact]
    public async Task A_track_waiting_on_a_paused_download_says_so()
    {
        var upgrades = new Api.CannedUpgrades { DownloadsPaused = true };
        upgrades.Start(Api.SyntheticCrateside.Judged);
        await using var services = new ServiceCollection()
            .AddSingleton<IPremiumUpgrades>(upgrades)
            .AddSingleton<ISetLinks>(new NoSets())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var row = new TrackRow
        {
            TrackKey = Api.SyntheticCrateside.Judged,
            Title = "The Examples - Synthetic Song",
        };

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<PremiumTrack>(
                    ParameterView.FromDictionary(
                        new Dictionary<string, object?> { [nameof(PremiumTrack.Row)] = row }
                    )
                )
            ).ToHtmlString()
        );

        Assert.Contains("Waiting on YouTube: downloads are paused.", html);
        Assert.Contains("The files below stay as they are until then.", html);
    }

    private sealed class NoSets : ISetLinks
    {
        public IReadOnlyList<string> Using(IReadOnlyCollection<string> samples) => [];

        public OpenSet ReadOpenSet() => throw new NotSupportedException();

        public SetRelink Relink(IReadOnlyList<SampleMove> moves) =>
            throw new NotSupportedException();
    }

    private static PremiumView Running(PremiumAudio audio) =>
        new()
        {
            Audio = audio,
            DownloadsPaused = false,
            WaitingDownloads = 0,
        };

    private static PremiumView Paused(SessionOutcome reason, int waiting) =>
        new()
        {
            Audio = PremiumAudio.Premium,
            DownloadsPaused = true,
            Reason = reason,
            LastCheckedAt = DateTimeOffset.UnixEpoch,
            WaitingDownloads = waiting,
        };

    private static async Task<string> RenderAsync<TComponent>(IPremiumViewReader reader)
        where TComponent : IComponent
    {
        await using var services = new ServiceCollection()
            .AddSingleton(reader)
            .AddSingleton<IPremiumUpgrades>(new Api.CannedUpgrades())
            .AddSingleton(new StageHub())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TComponent>()).ToHtmlString()
        );
    }

    private sealed class Reader(PremiumView view) : IPremiumViewReader
    {
        public Task<PremiumView> ReadAsync(CancellationToken ct = default) => Task.FromResult(view);

        public Task<PremiumView> CheckAsync(CancellationToken ct = default) => ReadAsync(ct);

        public Task<PremiumView> ChooseAsync(PremiumAudio audio, CancellationToken ct = default) =>
            ReadAsync(ct);
    }
}
