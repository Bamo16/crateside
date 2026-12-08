namespace Crateside.Core.Merging;

/// <summary>The one gain that fits the instrumental onto the source by least squares, over chosen frames (ADR 0125).</summary>
public static class MergeGain
{
    /// <summary>Null when the chosen frames hold no instrumental to fit.</summary>
    public static double? Fit(float[] source, float[] instrumental, bool[] frames)
    {
        double across = 0,
            power = 0;

        ForEachSample(
            frames,
            Math.Min(source.Length, instrumental.Length),
            i =>
            {
                across += (double)source[i] * instrumental[i];
                power += (double)instrumental[i] * instrumental[i];
            }
        );

        return power > 0 && across > 0 ? across / power : null;
    }

    /// <summary>The source minus the gained instrumental, against the source, in dB over a span's audible frames; null when it has none.</summary>
    public static double? NullDb(
        float[] source,
        float[] instrumental,
        SampleSpan span,
        double gain,
        bool[] audible
    )
    {
        double residual = 0,
            whole = 0;
        var end = Math.Min(span.End, Math.Min(source.Length, instrumental.Length));

        for (var i = span.Start; i < end; i++)
        {
            if (!audible[i / MergeLines.FrameSamples])
                continue;

            var left = source[i] - (gain * instrumental[i]);

            residual += left * left;
            whole += (double)source[i] * source[i];
        }

        return whole > 0 ? 10 * Math.Log10(Math.Max(residual, 1e-30) / whole) : null;
    }

    /// <summary>Frames above <see cref="MergeLines.AudibleAboveDbfs"/>.</summary>
    public static bool[] Audible(ReadOnlySpan<float> mono) =>
        [.. VocalSilence.FrameLevels(mono).Select(level => level > MergeLines.AudibleAboveDbfs)];

    /// <summary>The frames that lie wholly inside any of the spans.</summary>
    public static bool[] FramesIn(IEnumerable<SampleSpan> spans, int frameCount)
    {
        var frames = new bool[frameCount];

        foreach (var span in spans)
        {
            var first = (span.Start + MergeLines.FrameSamples - 1) / MergeLines.FrameSamples;
            var last = Math.Min(frameCount, span.End / MergeLines.FrameSamples);

            for (var frame = first; frame < last; frame++)
                frames[frame] = true;
        }

        return frames;
    }

    private static void ForEachSample(bool[] frames, int length, Action<int> each)
    {
        for (var frame = 0; frame < frames.Length; frame++)
        {
            if (!frames[frame])
                continue;

            var end = Math.Min(length, (frame + 1) * MergeLines.FrameSamples);

            for (var i = frame * MergeLines.FrameSamples; i < end; i++)
                each(i);
        }
    }
}
