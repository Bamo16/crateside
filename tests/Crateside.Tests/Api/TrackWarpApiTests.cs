using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AbleKit.Analysis;
using Crateside.Core.Tracks;

namespace Crateside.Tests.Api;

public sealed class TrackWarpApiTests : IAsyncLifetime
{
    private const string Upload = "https://www.youtube.com/watch?v=abcdefghijk";

    private static readonly double[][] Markers =
    [
        [0.5, 0],
        [2.5, 4],
        [4.5, 8],
    ];

    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync()
    {
        _crateside = await SyntheticCrateside.StartAsync();

        // The track's instrumental and karaoke cuts both hold the warp, so a save writes both.
        var instrumental = _crateside.Instrumental;
        var karaoke = Path.Combine(
            Path.GetDirectoryName(instrumental)!,
            "Synthetic Song (Karaoke).flac"
        );
        File.Copy($"{instrumental}.asd", $"{karaoke}.asd");
        Stem(instrumental, "Instrumental - Full");
        Stem(karaoke, "Karaoke");
        _crateside.JudgedSamples.Add(new TrackSample { Path = karaoke, Label = "Karaoke" });
        _crateside.JudgedSamples[0] = _crateside.JudgedSamples[0] with
        {
            SourceTrackKey = "abcdefghijk",
        };
        _crateside.JudgedSamples[1] = _crateside.JudgedSamples[1] with
        {
            SourceTrackKey = "abcdefghijk",
        };
    }

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    private string Karaoke => _crateside.JudgedSamples[1].Path;

    private string[] Sidecars => [$"{_crateside.Instrumental}.asd", $"{Karaoke}.asd"];

    [Fact]
    public async Task A_save_writes_the_markers_to_every_stem_and_undo_puts_each_sidecar_back_byte_for_byte()
    {
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var saved = await ApplyAsync(Markers);
        var body = await Read(saved);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(2, body.GetProperty("stems").GetArrayLength());

        foreach (var sidecar in Sidecars)
        {
            var written = AnalysisFile.Read(sidecar).Warp.Markers;

            Assert.Equal(4, written.Count);
            Assert.Equal(new WarpMarker(4.5, 8), written[2], MarkerPositions.Comparer);
            Assert.Equal(8.03125, written[3].Beat, 9);
            Assert.Equal(4.515625, written[3].Seconds, 9);
        }

        Assert.NotEqual(before[0], File.ReadAllBytes(Sidecars[0]));

        using var undone = await UndoAsync(body.GetProperty("save").GetString()!);

        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());

        using var again = await UndoAsync(body.GetProperty("save").GetString()!);

        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task A_sidecar_saved_over_between_the_plan_and_the_save_is_a_412_and_nothing_is_written()
    {
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();
        _crateside.AfterWarpPlanned = () =>
            File.SetLastWriteTimeUtc(Sidecars[0], DateTime.UtcNow.AddMinutes(1));

        using var response = await ApplyAsync(Markers);
        var body = await Read(response);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("Changed", body.GetProperty("outcome").GetString());
        Assert.Equal(_crateside.Instrumental, body.GetProperty("stem").GetString());
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    [Fact]
    public async Task An_undo_after_a_sidecar_was_saved_over_is_a_412_and_changes_nothing()
    {
        using var saved = await ApplyAsync(Markers);
        var id = (await Read(saved)).GetProperty("save").GetString()!;
        File.SetLastWriteTimeUtc(Sidecars[1], DateTime.UtcNow.AddMinutes(1));
        var after = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var undone = await UndoAsync(id);

        Assert.Equal(HttpStatusCode.PreconditionFailed, undone.StatusCode);
        Assert.Equal(after, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    [Fact]
    public async Task Stems_holding_different_warps_are_a_409_and_nothing_is_written()
    {
        var other = AnalysisFile.Read(Sidecars[1]);
        (
            other with
            {
                Warp = other.Warp with
                {
                    Markers = [new(0.6, 0), new(2.6, 4), new(2.615625, 4.03125)],
                },
            }
        ).Write(Sidecars[1]);
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var response = await ApplyAsync(Markers);
        var body = await Read(response);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Disagree", body.GetProperty("outcome").GetString());
        Assert.Equal(2, body.GetProperty("stems").GetArrayLength());
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    [Fact]
    public async Task A_track_with_no_warp_is_a_422_and_unusable_markers_a_400()
    {
        using var none = await _crateside.Client.PostAsJsonAsync(
            $"/api/tracks/{SyntheticCrateside.Filed}/warp",
            new { markers = Markers },
            TestContext.Current.CancellationToken
        );
        using var backwards = await ApplyAsync([
            [0.5, 0],
            [0.4, 4],
        ]);
        using var single = await ApplyAsync([
            [0.5, 0],
        ]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, none.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, backwards.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, single.StatusCode);
    }

    [Fact]
    public async Task An_unknown_track_is_a_404()
    {
        using var response = await _crateside.Client.PostAsJsonAsync(
            "/api/tracks/NoSuchTrack1/warp",
            new { markers = Markers },
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<HttpResponseMessage> ApplyAsync(double[][] markers) =>
        _crateside.Client.PostAsJsonAsync(
            $"/api/tracks/{SyntheticCrateside.Judged}/warp",
            new { markers },
            TestContext.Current.CancellationToken
        );

    private Task<HttpResponseMessage> UndoAsync(string save) =>
        _crateside.Client.PostAsJsonAsync(
            $"/api/tracks/{SyntheticCrateside.Judged}/warp/undo",
            new { save },
            TestContext.Current.CancellationToken
        );

    private static Task<JsonElement> Read(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static void Stem(string path, string preset)
    {
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"),
            path,
            overwrite: true
        );

        using var file = TagLib.File.Create(path);
        file.Tag.Comment = $"stemforge/0.4.0.0 | preset: {preset} | source: {Upload}";
        file.Save();
    }
}
