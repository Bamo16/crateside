using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

public sealed class OnsetDetectorTests
{
    private const int Rate = 44_100;

    [Fact]
    public void Clicks_are_found_at_the_start_of_their_attack()
    {
        int[] attacks = [Rate / 2, Rate, 3 * Rate / 2, 2 * Rate];

        var found = new OnsetDetector().Detect(Clicks(attacks, seconds: 3));

        Assert.Equal(attacks.Length, found.Count);

        foreach (var (attack, transient) in attacks.Zip(found))
            Assert.InRange(transient.Position - attack, -0.005 * Rate, 0.005 * Rate);
    }

    [Fact]
    public void The_strongest_transient_has_energy_one_and_the_rest_less()
    {
        var found = new OnsetDetector().Detect(
            Clicks([Rate / 2, Rate], seconds: 2, levels: [0.9f, 0.3f])
        );

        Assert.Equal(1f, found[0].Energy);
        Assert.InRange(found[1].Energy, 0f, 0.99f);
    }

    [Fact]
    public void Silence_has_no_transients() =>
        Assert.Empty(
            new OnsetDetector().Detect(new DecodedAudio(new float[2 * Rate * 2], 2, Rate))
        );

    [Fact]
    public void A_stem_with_nothing_above_the_floor_has_no_transients_though_it_has_attacks()
    {
        int[] attacks = [Rate / 2, Rate, 3 * Rate / 2, 2 * Rate];
        var bleed = Clicks(attacks, seconds: 3, levels: [0.002f, 0.002f, 0.002f, 0.002f]);

        Assert.Empty(new OnsetDetector().Detect(bleed));
        Assert.True(
            new OnsetDetector(new OnsetSettings { FloorDb = float.NegativeInfinity })
                .Detect(bleed)
                .Count >= attacks.Length
        );
    }

    [Fact]
    public void A_quiet_hit_beside_a_loud_one_is_dropped_and_the_loud_one_stays_the_strongest()
    {
        var found = new OnsetDetector().Detect(
            Clicks([Rate / 2, Rate, 3 * Rate / 2], seconds: 3, levels: [0.8f, 0.002f, 0.5f])
        );

        Assert.Equal(
            [Rate / 2, 3 * Rate / 2],
            found.Select(hit => Math.Round(hit.Position / (0.1 * Rate)) * 0.1 * Rate)
        );
        Assert.Equal(1f, found.Max(hit => hit.Energy));
    }

    [Fact]
    public void The_detector_says_which_version_of_the_rule_found_a_list() =>
        Assert.Equal("onsets 3", new OnsetDetector().Version);

    [Fact]
    public void A_hit_on_a_near_silent_background_is_placed_at_its_attack_not_before_it()
    {
        var attack = Rate;
        var audio = Swell(attack, seconds: 2);

        var hit = new OnsetDetector().Detect(audio).MaxBy(transient => transient.Energy)!;
        var uncapped = new OnsetDetector(new OnsetSettings { FloorCapDb = null })
            .Detect(audio)
            .MaxBy(transient => transient.Energy)!;

        Assert.InRange(hit.Position - attack, -0.004 * Rate, 0.004 * Rate);
        // Without the cap the halfway point counts from the near-silent floor and lands in the swell.
        Assert.True(uncapped.Position < attack - 0.004 * Rate);
    }

    /// <summary>
    /// Noise that swells from -90 dBFS over 30 ms to -35 dBFS, then rises over 2 ms to a hit at
    /// -2 dBFS that decays over 100 ms, as a drum split from a mix does out of its bleed.
    /// </summary>
    private static DecodedAudio Swell(int attack, int seconds)
    {
        var random = new Random(54);
        var samples = new float[seconds * Rate * 2];
        var swell = (int)(0.03 * Rate);

        for (var i = -swell; i < Rate / 5; i++)
        {
            var level =
                i < 0
                    ? MathF.Pow(10, (-90f + 55f * (i + swell) / swell) / 20)
                    : MathF.Max(
                        MathF.Pow(10, -35f / 20),
                        0.8f * Math.Min(1f, i / (0.002f * Rate)) * MathF.Exp(-i / (0.1f * Rate))
                    );
            var value = level * (float)(random.NextDouble() * 2 - 1);
            samples[(attack + i) * 2] = value;
            samples[(attack + i) * 2 + 1] = value;
        }

        return new DecodedAudio(samples, 2, Rate);
    }

    /// <summary>Stereo bursts of noise that rise over 2 ms and decay over 100 ms.</summary>
    private static DecodedAudio Clicks(int[] attacks, int seconds, float[]? levels = null)
    {
        var random = new Random(54);
        var samples = new float[seconds * Rate * 2];

        for (var a = 0; a < attacks.Length; a++)
        {
            var level = levels?[a] ?? 0.8f;

            for (var i = 0; i < Rate / 5 && attacks[a] + i < seconds * Rate; i++)
            {
                var envelope = Math.Min(1f, i / (0.002f * Rate)) * MathF.Exp(-i / (0.1f * Rate));
                var value = level * envelope * (float)(random.NextDouble() * 2 - 1);
                samples[(attacks[a] + i) * 2] += value;
                samples[(attacks[a] + i) * 2 + 1] += value;
            }
        }

        return new DecodedAudio(samples, 2, Rate);
    }
}
