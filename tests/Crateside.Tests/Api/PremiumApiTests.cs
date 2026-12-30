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
}
