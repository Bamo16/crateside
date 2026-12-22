using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AbleKit.Analysis;
using Crateside.Core.Ableton;
using Crateside.Core.Tracks;

namespace Crateside.Tests.Api;

public sealed class ClipStartTrueUpApiTests : IAsyncLifetime
{
    private const string Upload = "https://www.youtube.com/watch?v=abcdefghijk";

    private SyntheticCrateside _crateside = null!;

    public async ValueTask InitializeAsync()
    {
        _crateside = await SyntheticCrateside.StartAsync();

        // Two stems holding one warp whose clip starts at beat 2.5, between the bars at 0 and 4.
        var instrumental = _crateside.Instrumental;
        var karaoke = Path.Combine(
            Path.GetDirectoryName(instrumental)!,
            "Synthetic Song (Karaoke).flac"
        );
        File.Copy($"{instrumental}.asd", $"{karaoke}.asd");
        Stem(instrumental, "Instrumental - Full");
        Stem(karaoke, "Karaoke");

        foreach (var sidecar in new[] { $"{instrumental}.asd", $"{karaoke}.asd" })
        {
            var file = AnalysisFile.Read(sidecar);
            (
                file with
                {
                    Clip = file.Clip with
                    {
                        LoopOn = false,
                        LoopStart = 2.5,
                        LoopEnd = 18.5,
                        OutMarker = 18.5,
                        HiddenLoopStart = 2.5,
                        HiddenLoopEnd = 18.5,
                    },
                }
            ).Write(sidecar);
        }

        TrackSample Flagged(string path, string label) =>
            new()
            {
                Path = path,
                Label = label,
                SourceTrackKey = "abcdefghijk",
                IsInLibrary = true,
                Tempo = new WarpTempo(120, TempoShape.Steady, 120, 120, [])
                {
                    ClipStart = new ClipStartPosition(2.5, "1.3.3", false),
                },
            };

        _crateside.JudgedSamples[0] = Flagged(instrumental, "Instrumental - Full");
        _crateside.JudgedSamples.Add(Flagged(karaoke, "Karaoke"));
    }

    public ValueTask DisposeAsync() => _crateside.DisposeAsync();

    private string[] Sidecars =>
        [.. _crateside.JudgedSamples.Select(sample => $"{sample.Path}.asd")];

    [Fact]
    public async Task A_dry_run_lists_the_tracks_and_writes_nothing_and_is_the_default()
    {
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var response = await _crateside.Client.PostAsync(
            "/api/tracks/clip-starts/true-up",
            null,
            TestContext.Current.CancellationToken
        );
        var body = await Read(response);
        var track = body.GetProperty("tracks")[0];

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.Equal(1, body.GetProperty("wouldChange").GetInt32());
        Assert.Equal("WouldChange", track.GetProperty("outcome").GetString());
        Assert.Equal(2.5, track.GetProperty("fromBeat").GetDouble());
        Assert.Equal(4, track.GetProperty("toBeat").GetDouble());
        Assert.Equal(1.5, track.GetProperty("delta").GetDouble());
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    [Fact]
    public async Task A_run_shifts_every_stem_together_and_undo_puts_each_sidecar_back()
    {
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var response = await _crateside.Client.PostAsync(
            "/api/tracks/clip-starts/true-up?dryRun=false",
            null,
            TestContext.Current.CancellationToken
        );
        var body = await Read(response);
        var save = body.GetProperty("tracks")[0].GetProperty("save").GetString()!;

        Assert.Equal(1, body.GetProperty("changed").GetInt32());

        foreach (var sidecar in Sidecars)
        {
            var file = AnalysisFile.Read(sidecar);

            Assert.Equal(4, file.DefaultClip!.Start);
            Assert.Equal(20, file.Clip.LoopEnd, 6);
            Assert.Equal([0.5, 2.5, 2.515625], file.Warp.Markers.Select(m => m.Seconds), Near);
            Assert.Equal([1.5, 5.5, 5.53125], file.Warp.Markers.Select(m => m.Beat), Near);
        }

        using var undone = await _crateside.Client.PostAsJsonAsync(
            $"/api/tracks/{SyntheticCrateside.Judged}/warp/undo",
            new { save },
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    [Fact]
    public async Task A_track_still_in_Staging_is_skipped_and_not_written()
    {
        _crateside.JudgedSamples[1] = _crateside.JudgedSamples[1] with { IsInLibrary = false };
        var before = Sidecars.Select(File.ReadAllBytes).ToArray();

        using var response = await _crateside.Client.PostAsync(
            "/api/tracks/clip-starts/true-up?dryRun=false",
            null,
            TestContext.Current.CancellationToken
        );
        var body = await Read(response);
        var track = body.GetProperty("tracks")[0];

        Assert.Equal(0, body.GetProperty("changed").GetInt32());
        Assert.Equal("Skipped", track.GetProperty("outcome").GetString());
        Assert.Equal(before, Sidecars.Select(File.ReadAllBytes).ToArray());
    }

    private static readonly IEqualityComparer<double> Near = new NearDoubles();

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

    private sealed class NearDoubles : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-6;

        public int GetHashCode(double value) => 0;
    }
}
