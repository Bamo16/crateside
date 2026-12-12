namespace Crateside.Core.Merging;

/// <summary>A span of samples, end exclusive.</summary>
public readonly record struct SampleSpan(int Start, int End)
{
    public int Length => End - Start;

    public double StartSeconds => (double)Start / MergeLines.SampleRate;

    public double EndSeconds => (double)End / MergeLines.SampleRate;
}

/// <summary>Where the vocal stem is silent: 50 ms mono frames under <c>min(-45, p90 - 35)</c> dBFS (ADR 0125).</summary>
public static class VocalSilence
{
    private const double Floor = -200;

    /// <summary>Each 50 ms frame's RMS level in dBFS; a last part-frame counts as a frame.</summary>
    public static double[] FrameLevels(ReadOnlySpan<float> mono)
    {
        var count = (mono.Length + MergeLines.FrameSamples - 1) / MergeLines.FrameSamples;
        var levels = new double[count];

        for (var frame = 0; frame < count; frame++)
        {
            var start = frame * MergeLines.FrameSamples;
            var part = mono.Slice(start, Math.Min(MergeLines.FrameSamples, mono.Length - start));
            double sum = 0;

            foreach (var sample in part)
                sum += (double)sample * sample;

            levels[frame] = sum > 0 ? 10 * Math.Log10(sum / part.Length) : Floor;
        }

        return levels;
    }

    public static double Threshold(double[] levels)
    {
        if (levels.Length is 0)
            return MergeLines.SilentBelowDbfs;

        var sorted = levels.Order().ToArray();
        var p90 = sorted[(int)Math.Floor(0.9 * (sorted.Length - 1))];

        return Math.Min(MergeLines.SilentBelowDbfs, p90 - MergeLines.SilentUnderP90Db);
    }

    public static bool[] SilentFrames(ReadOnlySpan<float> vocalMono)
    {
        var levels = FrameLevels(vocalMono);
        var threshold = Threshold(levels);

        return [.. levels.Select(level => level < threshold)];
    }

    /// <summary>Runs of silent frames of 2 s or more, each trimmed by 0.1 s at both ends.</summary>
    public static IReadOnlyList<SampleSpan> Stretches(bool[] silent, int length)
    {
        var minFrames = (int)Math.Round(MergeLines.MinStretchSeconds * 20);
        var trim = (int)Math.Round(MergeLines.TrimSeconds * MergeLines.SampleRate);
        List<SampleSpan> stretches = [];
        var frame = 0;

        while (frame < silent.Length)
        {
            if (!silent[frame])
            {
                frame++;
                continue;
            }

            var first = frame;

            while (frame < silent.Length && silent[frame])
                frame++;

            if (frame - first < minFrames)
                continue;

            var start = (first * MergeLines.FrameSamples) + trim;
            var end = Math.Min(length, frame * MergeLines.FrameSamples) - trim;

            if (end > start)
                stretches.Add(new SampleSpan(start, end));
        }

        return stretches;
    }
}
