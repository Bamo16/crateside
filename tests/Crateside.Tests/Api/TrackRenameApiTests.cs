using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Api;

public sealed class TrackRenameApiTests : IAsyncLifetime
{
    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync() => _crateside = await SyntheticCrateside.StartAsync();

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    private string Renamed =>
        Path.Combine(
            Path.GetDirectoryName(_crateside.Instrumental)!,
            "Short Name (Instrumental - Full).flac"
        );

    [Fact]
    public async Task A_rename_moves_the_files_stores_the_name_and_notes_who_asked()
    {
        using var response = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "Short Name", requestedBy = "agent: coordination" }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken
        );

        Assert.False(body.GetProperty("dryRun").GetBoolean());
        Assert.Equal("Short Name", body.GetProperty("name").GetString());
        Assert.Equal("1 file + folder info", body.GetProperty("scope").GetString());
        Assert.Contains("Staging", body.GetProperty("detail").GetString());
        Assert.Equal(1, body.GetProperty("renamed").GetInt32());
        Assert.True(File.Exists(Renamed));
        Assert.False(File.Exists(_crateside.Instrumental));
        Assert.Equal(
            "Short Name",
            _crateside
                .Instructions.Read()
                .Single(track => track.TrackKey == SyntheticCrateside.Judged)
                .Name
        );

        var action = Assert.Single(_crateside.Actions.For(SyntheticCrateside.Judged));

        Assert.Equal(UserActionKind.Renamed, action.Kind);
        Assert.Equal("Short Name", action.Detail);
        Assert.Equal("agent: coordination", action.By);
    }

    [Fact]
    public async Task A_dry_run_returns_the_plan_and_touches_nothing()
    {
        using var response = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "Short Name", requestedBy = "agent: coordination" },
            "?dryRun=true"
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken
        );

        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.True(body.GetProperty("possible").GetBoolean());
        Assert.Equal(_crateside.Instrumental, body.GetProperty("renaming")[0].GetString());
        Assert.Equal("1 file + folder info", body.GetProperty("scope").GetString());
        Assert.True(File.Exists(_crateside.Instrumental));
        Assert.False(File.Exists(Renamed));
        Assert.Empty(_crateside.Instructions.Read());
        Assert.Empty(_crateside.Actions.All());
    }

    [Fact]
    public async Task What_the_page_refuses_is_a_409_and_a_dry_run_says_so_without_failing()
    {
        File.WriteAllBytes(Renamed, [9]);

        using var refused = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "Short Name", requestedBy = "maintainer" }
        );
        using var dry = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "Short Name", requestedBy = "maintainer" },
            "?dryRun=true"
        );

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.True(File.Exists(_crateside.Instrumental));
        Assert.Empty(_crateside.Actions.All());

        var body = await dry.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.OK, dry.StatusCode);
        Assert.False(body.GetProperty("possible").GetBoolean());
        Assert.Contains("already in", body.GetProperty("refusal").GetString());
    }

    [Fact]
    public async Task A_name_that_cannot_be_a_file_name_or_a_request_that_names_nobody_is_a_400()
    {
        using var unusable = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "a/b", requestedBy = "maintainer" }
        );
        using var nobody = await SendAsync(
            SyntheticCrateside.Judged,
            new { name = "Fine", requestedBy = " " }
        );

        Assert.Equal(HttpStatusCode.BadRequest, unusable.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, nobody.StatusCode);
        Assert.True(File.Exists(_crateside.Instrumental));
        Assert.Empty(_crateside.Actions.All());
    }

    [Fact]
    public async Task An_unknown_track_is_a_404()
    {
        using var response = await SendAsync(
            "NoSuchTrack1",
            new { name = "Fine", requestedBy = "maintainer" }
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<HttpResponseMessage> SendAsync(string trackKey, object body, string query = "") =>
        _crateside.Client.PostAsJsonAsync(
            $"/api/tracks/{trackKey}/rename{query}",
            body,
            TestContext.Current.CancellationToken
        );
}
