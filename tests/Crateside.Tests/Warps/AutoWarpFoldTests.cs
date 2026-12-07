using AbleKit.Analysis;
using Crateside.Core.Beats;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

public sealed class AutoWarpFoldTests : IDisposable
{
    private readonly string _root = Directory
        .CreateTempSubdirectory("crateside-fold-warp")
        .FullName;

    private readonly WrittenWarps _written = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Target => Path.Combine(_root, "Song (Vocal - Full).flac");

    private SidecarWriter Writer() =>
        new(SteadyHits.Decoder, SteadyHits.Detector(), _written, new TransientOrigins());

    private Task<WarpOutcome> WriteAsync(BeatReading reading)
    {
        File.WriteAllBytes(Target, [1, 2, 3]);

        return Writer()
            .StartAsync(
                Target,
                [],
                AutoWarpGrid.Of(reading)!,
                ct: TestContext.Current.CancellationToken
            );
    }

    /// <summary>The steady hits sit every 0.5 s from 0.25 s, so 240 BPM reads them as every eighth beat.</summary>
    private static BeatReading Fast(double downbeatMs, double confidence) =>
        new()
        {
            Bpm = 240,
            BeatOffsetMs = 250,
            DownbeatOffsetMs = downbeatMs,
            DownbeatConfidence = confidence,
            BeatsPerBar = 4,
        };

    [Fact]
    public async Task A_track_that_holds_at_its_read_tempo_still_gets_an_auto_warp_after_halving()
    {
        var outcome = await WriteAsync(Fast(downbeatMs: 750, confidence: 0.7));

        Assert.IsType<WarpOutcome.Started>(outcome);

        var file = AnalysisFile.Read($"{Target}.asd");
        var autoWarp = _written.Of(Target)?.AutoWarp;

        Assert.Equal(120, file.Warp.TempoAt(0) ?? 0, 0.5);
        Assert.NotNull(autoWarp);
        Assert.Equal(240, autoWarp.ReadBpm, 0);
        Assert.False(autoWarp.Fold?.Doubled);
        Assert.Equal(220, autoWarp.Fold?.Limit);
    }

    [Fact]
    public async Task A_halved_warp_puts_its_marker_on_the_beat_that_keeps_a_sure_downbeat()
    {
        await WriteAsync(Fast(downbeatMs: 750, confidence: 0.7));

        var marker = AnalysisFile.Read($"{Target}.asd").Warp.Markers[0];

        Assert.Equal(0.25, marker.Seconds, 2);
        Assert.Equal(3, marker.Beat);

        await WriteAsync(Fast(downbeatMs: 500, confidence: 0.7));

        var again = AnalysisFile.Read($"{Target}.asd").Warp.Markers[0];

        Assert.Equal(0, again.Seconds, 2);
        Assert.Equal(3, again.Beat);
    }

    [Fact]
    public async Task Without_a_sure_downbeat_a_halved_warp_keeps_the_readings_first_beat_and_says_it_may_be_the_off_beat()
    {
        await WriteAsync(Fast(downbeatMs: 500, confidence: 0.34));

        var marker = AnalysisFile.Read($"{Target}.asd").Warp.Markers[0];

        Assert.Equal(0, marker.Seconds, 2);
        Assert.Equal(0, marker.Beat);
        Assert.EndsWith(
            "so beat 1, which may be the off-beat",
            WarpWording.AutoWarpWhy(_written.Of(Target)!.AutoWarp!)
        );
    }

    [Fact]
    public async Task A_doubled_warp_is_written_at_twice_the_reading_with_its_marker_on_the_readings_beat()
    {
        // Hits every 0.5 s are every beat at 120, and every other beat at 240: read at 60 and doubled to 120.
        var outcome = await WriteAsync(
            new BeatReading
            {
                Bpm = 60,
                BeatOffsetMs = 250,
                Fold = new(100, 300),
            }
        );

        Assert.IsType<WarpOutcome.Started>(outcome);

        var file = AnalysisFile.Read($"{Target}.asd");

        Assert.Equal(120, file.Warp.TempoAt(0) ?? 0, 0.5);
        Assert.Equal(0.25, file.Warp.Markers[0].Seconds, 2);
        Assert.True(_written.Of(Target)?.AutoWarp?.Fold?.Doubled);
        Assert.StartsWith(
            "read 60.00, doubled to 120.",
            WarpWording.AutoWarpWhy(_written.Of(Target)!.AutoWarp!)
        );
    }
}
