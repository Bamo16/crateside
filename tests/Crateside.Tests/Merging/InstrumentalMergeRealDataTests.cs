using System.Text.Json;
using Crateside.Core;
using Crateside.Core.KeyDetection;
using Crateside.Core.Merging;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Tests.Merging;

/// <summary>ADR 0125's plan on the maintainer's own tracks, read where they are and never written; skips when they are absent.</summary>
public sealed class InstrumentalMergeRealDataTests
{
    private const int Channels = 2;

    [Fact]
    public async Task Ocean_Avenue_fits_at_3_85_dB_with_nothing_flagged()
    {
        var plan = await PlanAsync("LvyHVgocP_0");

        Assert.InRange(plan.GainDb, 3.83, 3.87);
        Assert.Equal(MergeOutcome.NothingToRestore, plan.Outcome);
    }

    [Fact]
    public async Task Gucci_Gucci_has_nothing_to_merge() =>
        Assert.Equal(MergeOutcome.NothingToMerge, (await PlanAsync("luP5bpqhrcE")).Outcome);

    [Fact]
    public async Task White_Flags_intro_flags()
    {
        var plan = await PlanAsync("wpf8JgkOrnQ");

        Assert.Contains(
            plan.Flagged,
            stretch => stretch.Span.StartSeconds < 1 && stretch.Span.EndSeconds is > 14 and < 17
        );
    }

    /// <summary>
    /// The hand merge drops a sample about every half second, so each 50 ms frame is compared at its own lag and the
    /// frames where the lag changes are left out. The source minus the vocal stands in for the instrumental.
    /// </summary>
    [Fact]
    public async Task Bring_A_Coats_stretches_agree_with_the_hand_merge()
    {
        var files = Find("kGpBZV9rbYs", "Vocal - Full", "Instrumental - Mix");
        var source = await MonoAsync(files.Source);
        var vocal = await MonoAsync(files.Stems[0]);
        var hand = await MonoAsync(files.Stems[1]);
        var standIn = new float[Math.Min(source.Length, vocal.Length)];

        for (var i = 0; i < standIn.Length; i++)
            standIn[i] = source[i] - vocal[i];

        var plan = MergePlan.Of(source, standIn, vocal);
        var frames = (hand.Length / MergeLines.FrameSamples) - 1;
        var lags = new int[frames];
        var residuals = new double[frames];

        Parallel.For(
            0,
            frames,
            frame => (lags[frame], residuals[frame]) = BestLag(hand, source, frame)
        );

        int compared = 0,
            agreed = 0;
        double same = 0,
            whole = 0;

        for (var frame = 1; frame < frames - 1; frame++)
        {
            // Within -50 dB of the source the hand merge's choice cannot be heard, so it is not compared.
            if (
                lags[frame] != lags[frame - 1]
                || lags[frame] != lags[frame + 1]
                || residuals[frame] is >= -90 and < -50
            )
                continue;

            var handTookSource = residuals[frame] < -90;
            var planTakesSource = plan.Stretches.Any(stretch =>
                frame * MergeLines.FrameSamples >= stretch.Span.Start
                && (frame + 1) * MergeLines.FrameSamples <= stretch.Span.End
            );

            compared++;

            if (handTookSource == planTakesSource)
                agreed++;

            if (handTookSource && planTakesSource)
            {
                var energy = Energy(source, frame * MergeLines.FrameSamples + lags[frame]);

                same += energy * Math.Pow(10, residuals[frame] / 10);
                whole += energy;
            }
        }

        Assert.True(agreed >= 0.95 * compared, $"{agreed} of {compared} frames agree");
        Assert.True(whole > 0, "no frame took the source in both");
        Assert.True(
            10 * Math.Log10(same / whole) < -100,
            $"{10 * Math.Log10(same / whole):0.0} dB"
        );
    }

    private static async Task<MergePlan> PlanAsync(string videoId)
    {
        var files = Find(videoId, "Vocal - Full", "Instrumental - Full");

        return MergePlan.Of(
            await MonoAsync(files.Source),
            await MonoAsync(files.Stems[1]),
            await MonoAsync(files.Stems[0])
        );
    }

    private static (int Lag, double ResidualDb) BestLag(float[] hand, float[] source, int frame)
    {
        var start = frame * MergeLines.FrameSamples;
        var best = (Lag: 0, Db: double.MaxValue);

        for (var lag = -80; lag <= 10; lag++)
        {
            if (start + lag < 0 || start + lag + MergeLines.FrameSamples > source.Length)
                continue;

            double residual = 0,
                whole = 0;

            for (var i = 0; i < MergeLines.FrameSamples; i++)
            {
                var s = source[start + lag + i];
                var d = hand[start + i] - s;

                residual += d * d;
                whole += s * s;
            }

            var db = whole > 0 ? 10 * Math.Log10(Math.Max(residual, 1e-30) / whole) : 0;

            if (db < best.Db)
                best = (lag, db);
        }

        return best;
    }

    private static double Energy(float[] signal, int start)
    {
        double sum = 0;

        for (
            var i = Math.Max(0, start);
            i < Math.Min(signal.Length, start + MergeLines.FrameSamples);
            i++
        )
            sum += signal[i] * signal[i];

        return sum;
    }

    private static async Task<float[]> MonoAsync(string path) =>
        await new PcmDecoder(new ProcessRunner(), "ffmpeg").DecodeAsync(
            path,
            null,
            channels: Channels
        )
            is DecodeOutcome.Decoded(var samples)
            ? MergePlan.Mono(samples, Channels)
            : throw new InvalidOperationException($"{path} did not decode");

    /// <summary>The upload's source from the source index, and its stems by label beside each other in Staging or the library.</summary>
    private static (string Source, string[] Stems) Find(string videoId, params string[] labels)
    {
        var index = new CratesidePaths().SourceIndexFile;

        Assert.SkipUnless(File.Exists(index), "No source index on this machine.");

        using var json = JsonDocument.Parse(File.ReadAllText(index));
        var source = json
            .RootElement.EnumerateArray()
            .Where(entry => entry.GetProperty("videoId").GetString() == videoId)
            .Select(entry => entry.GetProperty("path").GetString())
            .FirstOrDefault(File.Exists);

        Assert.SkipUnless(source is not null, $"The source of {videoId} is not on disk.");

        var paths = RealPaths.Create();
        var stem = Path.GetFileNameWithoutExtension(source);
        var stems = labels
            .Select(label =>
                new[] { paths.StagingFolder, paths.LibraryFolder }
                    .Where(root => root is { Length: > 0 })
                    .Select(root => Path.Combine(root, $"{stem} ({label}).flac"))
                    .FirstOrDefault(File.Exists)
            )
            .ToArray();

        Assert.SkipUnless(
            stems.All(path => path is not null),
            $"A stem of {videoId} is not on disk."
        );

        return (source!, [.. stems.OfType<string>()]);
    }
}
