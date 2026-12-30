using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Crateside.Tests.Api;

public sealed class PremiumApiTests : IAsyncLifetime
{
    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync() => _crateside = await SyntheticCrateside.StartAsync();

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    [Fact]
    public async Task The_pause_is_read_and_choosing_non_premium_ends_it()
    {
        var ct = TestContext.Current.CancellationToken;

        var paused = await _crateside.Client.GetFromJsonAsync<JsonObject>("/api/premium", ct);

        Assert.Equal("NotSignedIn", (string?)paused!["reason"]);
        Assert.Equal(3, (int?)paused["waitingDownloads"]);

        using var response = await _crateside.Client.PutAsJsonAsync(
            "/api/premium",
            new { audio = "NonPremium" },
            ct
        );
        var chosen = await response.Content.ReadFromJsonAsync<JsonObject>(ct);

        Assert.Equal("NonPremium", (string?)chosen!["audio"]);
        Assert.False((bool?)chosen["downloadsPaused"]);
    }

    [Fact]
    public async Task The_upgrade_is_counted_started_for_one_track_and_stopped()
    {
        var ct = TestContext.Current.CancellationToken;

        var counted = await _crateside.Client.GetFromJsonAsync<JsonObject>(
            "/api/premium/upgrade",
            ct
        );

        Assert.Equal(1, (int?)counted!["count"]);
        Assert.Equal(360, (double?)counted["estimateSeconds"]);
        Assert.Equal(SyntheticCrateside.Judged, (string?)counted["below"]![0]!["videoId"]);

        using var started = await _crateside.Client.PostAsync(
            $"/api/tracks/{SyntheticCrateside.Judged}/premium",
            null,
            ct
        );
        var running = await started.Content.ReadFromJsonAsync<JsonObject>(ct);

        Assert.True((bool?)running!["running"]);
        Assert.Equal("Fetching", (string?)running["tracks"]![0]!["step"]);

        using var stop = await _crateside.Client.PostAsync("/api/premium/upgrade/stop", null, ct);
        var stopped = await stop.Content.ReadFromJsonAsync<JsonObject>(ct);

        Assert.Equal(0, (int?)stopped!["total"]);
    }
}
