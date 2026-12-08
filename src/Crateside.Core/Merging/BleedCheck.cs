using Crateside.Core.SourceOffsets;

namespace Crateside.Core.Merging;

/// <summary>
/// How much the source holds that the gained instrumental lacks, in 300-4000 Hz, at a stretch's worst second
/// (ADR 0125, <i>Flagged stretches</i>).
/// </summary>
public sealed class BleedCheck
{
    private const int FramesPerWindow = 20;
    private const int MinFramesPerWindow = FramesPerWindow / 2;

    private readonly double[] _source;
    private readonly double[] _residual;
    private readonly double _loudest;

    private BleedCheck(double[] source, double[] residual)
    {
        _source = source;
        _residual = residual;
        _loudest = Windows(0, source.Length)
            .Select(window => Mean(source, window))
            .DefaultIfEmpty(0)
            .Max();
    }

    /// <summary>Reads the band energy of the source and of the residual once, for every stretch to be checked.</summary>
    public static BleedCheck Of(float[] source, float[] instrumental, double gain)
    {
        var length = Math.Min(source.Length, instrumental.Length);
        var residual = new float[length];

        for (var i = 0; i < length; i++)
            residual[i] = source[i] - (float)(gain * instrumental[i]);

        return new BleedCheck(BandEnergies(source, length), BandEnergies(residual, length));
    }

    /// <summary>The worst second's residual under the source, in dB; null when every second is too quiet to check.</summary>
    public double? WorstDb(SampleSpan span)
    {
        var first = (int)
            Math.Ceiling((span.Start - (MergeLines.BandFftSize / 2.0)) / MergeLines.FrameSamples);
        var end = (int)
            Math.Ceiling((span.End - (MergeLines.BandFftSize / 2.0)) / MergeLines.FrameSamples);

        first = Math.Max(0, first);
        end = Math.Min(_source.Length, end);

        double? worst = null;

        foreach (var window in Windows(first, end))
        {
            var level = Mean(_source, window);

            if (level <= 0 || 10 * Math.Log10(level / _loudest) < -MergeLines.IgnoreUnderLoudestDb)
                continue;

            var ratio = 10 * Math.Log10(Math.Max(Mean(_residual, window), 1e-30) / level);

            worst = worst is { } so ? Math.Max(so, ratio) : ratio;
        }

        return worst;
    }

    private static IEnumerable<Range> Windows(int first, int end)
    {
        for (var start = first; start < end; start += FramesPerWindow)
        {
            var stop = Math.Min(end, start + FramesPerWindow);

            if (stop - start >= MinFramesPerWindow || start == first)
                yield return start..stop;
        }
    }

    private static double Mean(double[] energies, Range window)
    {
        var (offset, count) = window.GetOffsetAndLength(energies.Length);
        double sum = 0;

        foreach (var energy in energies.AsSpan(offset, count))
            sum += energy;

        return count is 0 ? 0 : sum / count;
    }

    /// <summary>Hann-windowed 4096-point frames every 50 ms, the energy of the bins in the band.</summary>
    private static double[] BandEnergies(float[] signal, int length)
    {
        const int size = MergeLines.BandFftSize;
        var count = length < size ? 0 : ((length - size) / MergeLines.FrameSamples) + 1;
        var energies = new double[count];
        var low = (int)Math.Ceiling(MergeLines.BandLowHz * size / MergeLines.SampleRate);
        var high = (int)Math.Floor(MergeLines.BandHighHz * size / MergeLines.SampleRate);
        var hann = new float[size];

        for (var n = 0; n < size; n++)
            hann[n] = (float)(0.5 - (0.5 * Math.Cos(2 * Math.PI * n / size)));

        Parallel.For(
            0,
            count,
            frame =>
            {
                var data = new float[size * 2];
                var start = frame * MergeLines.FrameSamples;

                for (var n = 0; n < size; n++)
                    data[2 * n] = signal[start + n] * hann[n];

                Fft.Transform(data);

                double sum = 0;

                for (var bin = low; bin <= high; bin++)
                    sum +=
                        ((double)data[2 * bin] * data[2 * bin])
                        + ((double)data[(2 * bin) + 1] * data[(2 * bin) + 1]);

                energies[frame] = sum;
            }
        );

        return energies;
    }
}
