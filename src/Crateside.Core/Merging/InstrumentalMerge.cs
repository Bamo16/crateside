namespace Crateside.Core.Merging;

/// <summary>The maintainer's answer for one flagged stretch, named by the second it starts at.</summary>
public sealed record MergeChoice(double Start, bool Source);

/// <summary>Builds the merged instrumental: the source lowered by the gain in the chosen stretches, the instrumental elsewhere (ADR 0125).</summary>
public static class InstrumentalMerge
{
    /// <summary>A choice names a flagged stretch when its start is within this of the stretch's.</summary>
    private const double ChoiceTolerance = 0.0015;

    /// <summary>Whether each stretch takes the source: unflagged ones always, flagged ones as chosen; null when a flag has no choice.</summary>
    public static IReadOnlyList<MergeStretch>? Taking(
        MergePlan plan,
        IReadOnlyList<MergeChoice> choices
    )
    {
        List<MergeStretch> taking = [];

        foreach (var stretch in plan.Stretches)
        {
            if (!stretch.Flagged)
            {
                taking.Add(stretch);
                continue;
            }

            if (ChoiceFor(stretch, choices) is not { } choice)
                return null;

            if (choice.Source)
                taking.Add(stretch);
        }

        return taking;
    }

    public static MergeChoice? ChoiceFor(
        MergeStretch stretch,
        IReadOnlyList<MergeChoice> choices
    ) =>
        choices.FirstOrDefault(choice => Math.Abs(choice.Start - stretch.Start) <= ChoiceTolerance);

    /// <summary>The instrumental with <c>source / gain</c> in each stretch, a 50 ms linear fade inside both ends; as long as the instrumental.</summary>
    public static float[] Build(
        float[] source,
        float[] instrumental,
        int channels,
        double gain,
        IEnumerable<SampleSpan> stretches
    )
    {
        var merged = (float[])instrumental.Clone();
        var frames = Math.Min(source.Length, instrumental.Length) / channels;

        foreach (var span in stretches)
        {
            var end = Math.Min(span.End, frames);

            for (var frame = span.Start; frame < end; frame++)
            {
                var weight = Weight(frame - span.Start, end - frame);

                for (var channel = 0; channel < channels; channel++)
                {
                    var i = (frame * channels) + channel;

                    merged[i] = (float)(
                        ((1 - weight) * instrumental[i]) + (weight * source[i] / gain)
                    );
                }
            }
        }

        return merged;
    }

    /// <summary>
    /// The source minus the gained instrumental in each flagged stretch, each set to peak at -6 dBFS so it
    /// can be heard, and silence elsewhere.
    /// </summary>
    public static float[] WhatTheSourceAdds(
        float[] source,
        float[] instrumental,
        int channels,
        MergePlan plan
    )
    {
        var adds = new float[instrumental.Length];
        var frames = Math.Min(source.Length, instrumental.Length) / channels;
        var target = Math.Pow(10, -6 / 20.0);

        foreach (var stretch in plan.Flagged)
        {
            var from = stretch.Span.Start * channels;
            var to = Math.Min(stretch.Span.End, frames) * channels;
            float peak = 0;

            for (var i = from; i < to; i++)
            {
                adds[i] = source[i] - (float)(plan.Gain * instrumental[i]);
                peak = Math.Max(peak, Math.Abs(adds[i]));
            }

            if (peak <= 0)
                continue;

            var scale = (float)(target / peak);

            for (var i = from; i < to; i++)
                adds[i] *= scale;
        }

        return adds;
    }

    private static double Weight(int fromStart, int toEnd)
    {
        var fade = MergeLines.FrameSamples;
        var into = Math.Min(fromStart, toEnd - 1);

        return into >= fade ? 1 : (double)into / fade;
    }
}
