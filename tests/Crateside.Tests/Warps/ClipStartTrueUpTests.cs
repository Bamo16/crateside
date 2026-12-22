using AbleKit.Analysis;
using Crateside.Core.Ableton;
using Crateside.Core.Tracks;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

public sealed class ClipStartTrueUpTests
{
    private static readonly WarpMarker[] Steady =
    [
        new(0.3035, 1),
        new(2.3035, 5),
        new(4.3035, 9),
        new(4.3191, 9.03125),
    ];

    // A drifting warp: each stretch at its own tempo.
    private static readonly WarpMarker[] Drifting =
    [
        new(0.3, 0),
        new(2.2, 4),
        new(4.15, 8),
        new(6.0, 12),
        new(6.0156, 12.03125),
    ];

    private static AnalysisFile File(
        double start,
        WarpMarker[]? markers = null,
        double length = 16,
        bool loop = false
    ) =>
        new()
        {
            Audio = AudioAnalysis.FromSamples([.. Enumerable.Repeat(0.5f, 44_100 * 2)], 2, [], 3),
            Warp = new Warp { Markers = [.. markers ?? Steady] },
            Clip = new Clip
            {
                LoopStart = start,
                LoopEnd = start + length,
                OutMarker = start + length,
                HiddenLoopStart = start,
                HiddenLoopEnd = start + length,
                LoopOn = loop,
            },
            IsDefaultClipSaved = true,
        };

    private static AnalysisFile Applied(AnalysisFile file) =>
        WarpEdit.Apply(file, ClipStartTrueUp.Of(file)!.Draft);

    [Theory]
    [InlineData(34.5, 36, 1.5, 10)]
    [InlineData(34.25, 36, 1.75, 10)]
    [InlineData(33.75, 32, -1.75, 9)]
    [InlineData(34, 36, 2, 10)]
    [InlineData(33.5, 32, -1.5, 9)]
    [InlineData(2.75, 4, 1.25, 2)]
    public void The_start_moves_to_the_nearest_bar_line_and_a_tie_goes_up(
        double start,
        double to,
        double delta,
        int bar
    )
    {
        var shift = ClipStartTrue(start);

        Assert.Equal(to, shift.To);
        Assert.Equal(delta, shift.Delta, 9);
        Assert.Equal(bar, shift.Bar);
    }

    [Theory]
    [InlineData(34.5)]
    [InlineData(34.25)]
    [InlineData(34.0)]
    public void Every_marker_beat_and_the_clip_move_by_the_delta_and_the_audio_does_not(
        double start
    )
    {
        var file = File(start);
        var delta = ClipStartTrue(start).Delta;
        var after = Applied(file);

        Assert.Equal(
            file.Warp.Markers.Select(marker => marker.Seconds),
            after.Warp.Markers.Select(marker => marker.Seconds)
        );
        Assert.Equal(
            file.Warp.Markers.Select(marker => marker.Beat + delta),
            after.Warp.Markers.Select(marker => marker.Beat),
            new Close()
        );
        Assert.True(BarRuler.Of(null).IsBarLine(after.DefaultClip!.Start));
        Assert.Equal(file.Clip.LoopEnd + delta, after.Clip.LoopEnd, 6);
        Assert.Equal(file.Clip.OutMarker + delta, after.Clip.OutMarker, 6);
        Assert.Equal(file.Clip.HiddenLoopEnd + delta, after.Clip.HiddenLoopEnd, 6);
        Assert.Equal(file.Clip.HiddenLoopStart + delta, after.Clip.HiddenLoopStart, 6);
    }

    [Fact]
    public void A_marker_at_beat_one_and_a_start_at_thirty_four_and_a_half_land_as_Bamo_moved_them_by_hand()
    {
        var after = Applied(File(34.5, [new(0.3035, 1), new(2.3035, 5), new(2.3191, 5.03125)]));

        Assert.Equal(2.5, after.Warp.Markers[0].Beat, 9);
        Assert.Equal(0.3035, after.Warp.Markers[0].Seconds, 9);
        Assert.Equal(36, after.DefaultClip!.Start, 9);
    }

    [Fact]
    public void A_drifting_warp_keeps_each_stretchs_tempo_and_the_audio_under_the_clip_start()
    {
        var file = File(34.5, Drifting);
        var before = new Warp { Markers = [.. file.Warp.Markers] };
        var after = Applied(file);
        var shift = ClipStartTrue(34.5);

        // The same instant in the audio carries the beat that many later, at every point along the warp.
        foreach (var seconds in new[] { 0.3, 1.1, 2.2, 3.7, 5.2, 6.0 })
        {
            var was = WarpEdit.BeatAt(before, seconds)!.Value;
            var now = WarpEdit.BeatAt(after.Warp, seconds)!.Value;

            Assert.Equal(was + shift.Delta, now, 9);
        }

        Assert.Equal(
            WarpEdit.BeatAt(before, 6.0)!.Value - WarpEdit.BeatAt(before, 0.3)!.Value,
            WarpEdit.BeatAt(after.Warp, 6.0)!.Value - WarpEdit.BeatAt(after.Warp, 0.3)!.Value,
            9
        );
        Assert.Equal(before.SecondsAt(34.5)!.Value, after.Warp.SecondsAt(36)!.Value, 9);
    }

    [Fact]
    public void A_looped_clip_moves_its_loop_and_start_together()
    {
        var file = File(34.5, length: 8, loop: true) with
        {
            Clip = File(34.5, length: 8, loop: true).Clip with { SampleOffset = 0 },
        };
        var after = Applied(file);

        Assert.Equal(file.Clip.LoopStart + 1.5, after.Clip.LoopStart, 6);
        Assert.Equal(file.Clip.LoopEnd + 1.5, after.Clip.LoopEnd, 6);
        Assert.Equal(file.Clip.SampleOffset, after.Clip.SampleOffset, 6);
    }

    [Theory]
    [InlineData(36)]
    [InlineData(32)]
    [InlineData(0)]
    [InlineData(35.99999999)]
    public void A_start_already_on_a_bar_line_is_left_alone(double start)
    {
        Assert.Null(ClipStartTrueUp.Of(File(start)));
    }

    [Fact]
    public void A_start_a_hair_off_a_quarter_is_taken_from_the_quarter()
    {
        var shift = ClipStartTrue(34.50003);

        Assert.Equal(34.5, shift.From);
        Assert.Equal(1.5, shift.Delta, 9);
    }

    [Fact]
    public void Three_four_counts_bars_of_three_beats()
    {
        var file = File(7.5) with
        {
            Warp = new Warp { Markers = [.. Steady], TimeSignature = new TimeSignature(3, 4) },
        };

        var shift = ClipStartTrueUp.Of(file)!;

        Assert.Equal(9, shift.To);
        Assert.Equal(4, shift.Bar);
    }

    [Fact]
    public void The_selection_takes_flagged_library_tracks_and_leaves_Staging_ones_apart()
    {
        TrackRow Row(string key, bool inLibrary, bool offBar, bool guide = false) =>
            new()
            {
                TrackKey = key,
                Title = key,
                HasWarpGuide = guide,
                Samples =
                [
                    new TrackSample
                    {
                        Path = $"{key}.flac",
                        Label = "Vocal - Full",
                        IsInLibrary = inLibrary,
                        Tempo = new WarpTempo(120, TempoShape.Steady, 120, 120, [])
                        {
                            ClipStart = new ClipStartPosition(
                                offBar ? 34.5 : 36,
                                offBar ? "34.3.1" : "36",
                                !offBar
                            ),
                        },
                    },
                ],
            };

        var (eligible, staged) = ClipStartTrueUp.Select([
            Row("library-off", inLibrary: true, offBar: true),
            Row("library-on", inLibrary: true, offBar: false),
            Row("staging-off", inLibrary: false, offBar: true),
            Row("guide-off", inLibrary: true, offBar: true, guide: true),
        ]);

        Assert.Equal(["library-off"], eligible.Select(row => row.TrackKey));
        Assert.Equal(["staging-off", "guide-off"], staged.Select(row => row.TrackKey));
    }

    private static ClipStartShift ClipStartTrue(double start) => ClipStartTrueUp.Of(File(start))!;

    private sealed class Close : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-9;

        public int GetHashCode(double value) => 0;
    }
}
