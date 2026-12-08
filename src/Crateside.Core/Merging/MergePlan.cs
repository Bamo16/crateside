namespace Crateside.Core.Merging;

public enum MergeOutcome
{
    /// <summary>At least one stretch is flagged, and each flag needs the maintainer's choice.</summary>
    Ready,

    /// <summary>No vocal-silent stretch of 2 s or more.</summary>
    NothingToMerge,

    /// <summary>No stretch is flagged, so the merge would be the instrumental.</summary>
    NothingToRestore,

    /// <summary>No stretch nulls: the source is not the one the stems were cut from.</summary>
    DoesNotLineUp,
}

/// <param name="NullDb">The broadband residual under the source over the stretch's audible instrumental; null when it has none.</param>
/// <param name="WorstDb">The residual under the source in the vocal band at its worst second; null when every second is too quiet.</param>
public sealed record MergeStretch(SampleSpan Span, double? NullDb, double? WorstDb, bool Flagged)
{
    /// <summary>The second the stretch starts at, to the millisecond, which names it to a choice.</summary>
    public double Start => Math.Round(Span.StartSeconds, 3);

    public double End => Math.Round(Span.EndSeconds, 3);
}

/// <summary>Which stretches of a track take the source, at what gain, and which need a listener (ADR 0125).</summary>
/// <param name="Gain">The instrumental times this fits the source; the merge lowers the source by it.</param>
public sealed record MergePlan(
    MergeOutcome Outcome,
    double Gain,
    IReadOnlyList<MergeStretch> Stretches
)
{
    public double GainDb => 20 * Math.Log10(Gain);

    public IReadOnlyList<MergeStretch> Flagged => [.. Stretches.Where(stretch => stretch.Flagged)];

    /// <summary>Plans from the three files mixed to mono, all on one timeline at 44.1 kHz.</summary>
    public static MergePlan Of(float[] source, float[] instrumental, float[] vocal)
    {
        var length = Math.Min(source.Length, instrumental.Length);
        var silent = VocalSilence.SilentFrames(vocal);
        var spans = VocalSilence.Stretches(silent, Math.Min(length, vocal.Length));

        if (spans is [])
            return new MergePlan(MergeOutcome.NothingToMerge, 1, []);

        var audible = MergeGain.Audible(instrumental);
        var frames = Math.Min(silent.Length, audible.Length);
        var first = MergeGain.Fit(
            source,
            instrumental,
            [.. Enumerable.Range(0, frames).Select(frame => silent[frame] && audible[frame])]
        );

        if (first is not { } rough)
            return Unaligned(spans);

        var nulling = spans
            .Where(span =>
                MergeGain.NullDb(source, instrumental, span, rough, audible)
                    is < MergeLines.NullsBelowDb
            )
            .ToList();

        if (nulling is [])
            return Unaligned(spans);

        var inNulling = MergeGain.FramesIn(nulling, audible.Length);
        var gain =
            MergeGain.Fit(
                source,
                instrumental,
                [.. inNulling.Select((inside, frame) => inside && audible[frame])]
            ) ?? rough;
        var bleed = BleedCheck.Of(source, instrumental, gain);
        var stretches = spans
            .Select(span =>
            {
                var worst = bleed.WorstDb(span);

                return new MergeStretch(
                    span,
                    MergeGain.NullDb(source, instrumental, span, gain, audible),
                    worst,
                    worst is > MergeLines.FlagAboveDb
                );
            })
            .ToList();

        return new MergePlan(
            stretches.Any(stretch => stretch.Flagged)
                ? MergeOutcome.Ready
                : MergeOutcome.NothingToRestore,
            gain,
            stretches
        );
    }

    /// <summary>Mixes interleaved channels to mono by their mean.</summary>
    public static float[] Mono(float[] interleaved, int channels)
    {
        if (channels is 1)
            return interleaved;

        var mono = new float[interleaved.Length / channels];

        for (var frame = 0; frame < mono.Length; frame++)
        {
            float sum = 0;

            for (var channel = 0; channel < channels; channel++)
                sum += interleaved[(frame * channels) + channel];

            mono[frame] = sum / channels;
        }

        return mono;
    }

    private static MergePlan Unaligned(IReadOnlyList<SampleSpan> spans) =>
        new(
            MergeOutcome.DoesNotLineUp,
            1,
            [.. spans.Select(span => new MergeStretch(span, null, null, false))]
        );
}
