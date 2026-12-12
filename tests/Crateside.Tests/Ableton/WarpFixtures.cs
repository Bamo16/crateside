using AbleKit.Analysis;
using Crateside.Core.Ableton;

namespace Crateside.Tests.Ableton;

/// <summary>Warps built from stretches of bars at a tempo, as a saved default clip would hold them.</summary>
internal static class WarpFixtures
{
    public const int SampleRate = 44100;

    public static WarpTempo Of(Saved saved) =>
        WarpTempo.Of(saved.Clip, saved.Warp, saved.Overview, SampleRate)
        ?? throw new InvalidOperationException("no tempo");

    /// <summary>Markers at each change of tempo, and a default clip from bar <paramref name="startBar"/> to the end.</summary>
    public static Saved Warp(int startBar, params (int Bars, double Bpm)[] segments)
    {
        List<WarpMarker> markers = [new(0, 0)];
        double seconds = 0,
            beat = 0;

        foreach (var (bars, bpm) in segments)
        {
            seconds += bars * 4 * 60 / bpm;
            beat += bars * 4;
            markers.Add(new(seconds, beat));
        }

        var last = segments[^1].Bpm;
        markers.Add(new(seconds + 60 / last / 32, beat + 1.0 / 32));

        return new Saved(new DefaultClip((startBar - 1) * 4, beat), new Warp { Markers = markers });
    }

    /// <summary>Two bars at <paramref name="low"/>, two at <paramref name="high"/>, and so on: no eight bars hold a line.</summary>
    public static (int Bars, double Bpm)[] Alternating(double low, double high, int bars) =>
        [.. Enumerable.Range(0, bars / 2).Select(i => (2, i % 2 == 0 ? low : high))];

    /// <summary>One bar at each step from <paramref name="from"/> to <paramref name="to"/>: an intro ramping up, or a slide between sections.</summary>
    public static (int Bars, double Bpm)[] Ramp(double from, double to, int bars) =>
        [.. Enumerable.Range(0, bars).Select(i => (1, from + (to - from) * i / (bars - 1)))];

    public static double Seconds((int Bars, double Bpm)[] segments) =>
        segments.Sum(segment => segment.Bars * 4 * 60 / segment.Bpm);

    public static SampleOverview Silent(double from)
    {
        const int perBin = 128;
        var silentBin = (int)(from * SampleRate / perBin);

        return Overview([
            .. Enumerable.Range(0, silentBin + 100_000).Select(bin => bin < silentBin ? 0.5f : 0f),
        ]);
    }

    /// <summary>A mono overview of 128-frame bins, each peaking at the value given.</summary>
    public static SampleOverview Overview(float[] peaks) =>
        new()
        {
            Levels = [peaks.SelectMany(peak => new[] { (Half)0, (Half)peak }).ToArray()],
            SamplesPerBinLog2 = 7,
            ChannelCount = 1,
        };

    /// <summary>What a tempo is read from: a saved clip, its warp, and perhaps an overview.</summary>
    public sealed record Saved(DefaultClip Clip, Warp Warp, SampleOverview? Overview = null);
}
