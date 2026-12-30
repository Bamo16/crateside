using System.Globalization;
using Crateside.Core.Warps;

namespace Crateside.Core.SourceOffsets;

/// <summary>One 5 s stretch of the new audio against the same moment of the old.</summary>
/// <param name="Offset">Samples; the new audio's sample n matches the old one's sample n + this.</param>
internal sealed record StartWindow(double Start, int Offset, double Psr, bool Agrees)
{
    public bool Confident => Psr >= OffsetVerdicts.MinPsr;
}

/// <summary>
/// Whether new audio of the same recording sits where the old does, so a warp fits it (ADR 0128):
/// ADR 0111's windows, each correlated against the second either side of the same moment.
/// </summary>
public static class StartCheck
{
    private const double ReachSeconds = 1;

    /// <summary>A loop matches itself a beat away as well as in place, and then its place decides.</summary>
    private const double SamePeak = 0.9;

    /// <summary>Why a warp made on <paramref name="old"/> may be off on <paramref name="made"/>, or null when it fits.</summary>
    public static string? Refusal(DecodedAudio old, DecodedAudio made, CancellationToken ct) =>
        old.SampleRate != made.SampleRate
            ? "has another sample rate than the old"
            : Decide(
                Windows(
                    SourceOffsetPass.Mono(old),
                    SourceOffsetPass.Mono(made),
                    made.SampleRate,
                    ct
                ),
                made.SampleRate
            );

    /// <summary>The windows loud enough to compare, in order.</summary>
    internal static IReadOnlyList<StartWindow> Windows(
        float[] old,
        float[] made,
        int rate,
        CancellationToken ct = default
    )
    {
        if (made.Length is 0)
            return [];

        var size = Math.Min((int)(OffsetMeasurer.WindowSeconds * rate), made.Length);
        var reach = (int)(ReachSeconds * rate);
        var near = (int)OffsetVerdicts.Samples(OffsetVerdicts.AgreeMs, rate);
        List<StartWindow> windows = [];

        foreach (var start in OffsetMeasurer.Starts(made.Length, size))
        {
            ct.ThrowIfCancellationRequested();

            var from = Math.Max(0, start - reach);
            var to = Math.Min(old.Length, start + size + reach);
            var window = made.AsSpan(start, size);

            if (from >= to || OffsetMeasurer.IsSilent(window))
                continue;

            var (found, _) = new MixCorrelator(old[from..to], rate, size).Correlate(window, []);
            var place = found.IndexOfLag(start - from);
            var last = found.Values.Length - 1;
            var best = found.ArgMax(Math.Max(0, place - reach), Math.Min(last, place + reach));
            var here = found.ArgMax(Math.Max(0, place - near), Math.Min(last, place + near));
            var agrees = found.Values[here] >= SamePeak * found.Values[best];
            var peak = agrees ? here : best;

            windows.Add(
                new StartWindow((double)start / rate, peak - place, found.Psr(peak), agrees)
            );
        }

        return windows;
    }

    /// <summary>What is said where too little of the audio could be compared: never taken for a fit.</summary>
    public const string Unmeasured =
        "could not be compared with the old closely enough to know a warp still fits";

    internal static string? Decide(IReadOnlyList<StartWindow> windows, int rate)
    {
        var sure = windows.Where(window => window.Confident).ToArray();

        if (
            sure.Length < Math.Clamp(windows.Count, 1, OffsetVerdicts.MinConfident)
            || (double)sure.Length / windows.Count < OffsetVerdicts.MinShare
        )
            return Unmeasured;

        var off = sure.Where(window => !window.Agrees).ToArray();

        // One stray window is a repeat; two in a row on one offset are a stretch that moved.
        var moved = sure.Zip(sure.Skip(1))
            .Any(pair =>
                !pair.First.Agrees
                && !pair.Second.Agrees
                && IsSame(pair.First.Offset, pair.Second.Offset, rate)
            );

        if (!moved && (double)off.Length / sure.Length <= 1 - OffsetVerdicts.SteadyShare)
            return null;

        var main = off.Select(window => window.Offset).Order().ElementAt(off.Length / 2);

        return
            off.Count(window => IsSame(window.Offset, main, rate))
            >= OffsetVerdicts.SteadyShare * sure.Length
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"starts {Math.Abs(main) * 1000.0 / rate:0.#} ms {(main < 0 ? "later" : "earlier")} than the old"
            )
            : "does not line up with the old all the way through";
    }

    private static bool IsSame(int one, int other, int rate) =>
        Math.Abs(one - other) <= OffsetVerdicts.Samples(OffsetVerdicts.AgreeMs, rate);
}
