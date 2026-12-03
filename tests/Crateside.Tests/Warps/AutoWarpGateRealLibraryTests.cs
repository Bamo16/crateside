using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Samples;
using Crateside.Core.Tempo;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

/// <summary>Why a reading beatdetect calls moving still gets an auto warp: the 10 ms check tells steady tracks from moving ones without it (#135).</summary>
public sealed class AutoWarpGateRealLibraryTests
{
    private const double WandersAt = 0.7;
    private const int MinToJudge = 20;

    // The steady share was 25 of 45 against 4 of 50 when #135 was decided, 15 of 32 against 3 of 49
    // on 2026-12-03: the shares move as readings and warps change, the gap between them does not.
    private const int SteadyHoldsTimesMoreOften = 3;

    private static readonly CratesidePaths Paths = RealPaths.Create();
    private static readonly BeatReader Readings = new(
        new ProcessRunner(),
        Environment.SpecialFolder.ApplicationData.GetFolderPath("crateside", "beats.json")
    );

    [Fact]
    public void Steady_tracks_beatdetect_calls_moving_hold_one_tempo_far_more_often_than_moving_tracks()
    {
        Assert.SkipUnless(Directory.Exists(Paths.LibraryFolder), "The library is not here.");

        var written = new WrittenWarps(Paths);
        var warps = new WarpTempoReader();
        var checks = Directory
            .EnumerateFiles(Paths.LibraryFolder, "*.flac", SearchOption.AllDirectories)
            .Where(path =>
                Readings.Read(path)
                    is { Bpm: not null, TempoWander: { } wander, Segments: var segments }
                && (wander >= WandersAt || segments.Count > 1)
                && !written.IsCratesides(path)
            )
            .Select(path => (warps.Read(path)?.Shape, Held: Holds(path)))
            .Where(check => check is { Shape: not null, Held: not null })
            .ToArray();
        bool[] steady =
        [
            .. checks
                .Where(check => check.Shape is TempoShape.Steady)
                .Select(check => check.Held is true),
        ];
        bool[] moving =
        [
            .. checks
                .Where(check => check.Shape is not TempoShape.Steady)
                .Select(check => check.Held is true),
        ];

        Assert.SkipWhen(
            steady.Length < MinToJudge || moving.Length < MinToJudge,
            $"Only {steady.Length} steady and {moving.Length} moving tracks have a reading from a "
                + "build that reports wander."
        );

        var (steadyHeld, movingHeld) = (steady.Count(held => held), moving.Count(held => held));

        Assert.True(
            steadyHeld * moving.Length >= SteadyHoldsTimesMoreOften * movingHeld * steady.Length,
            $"{steadyHeld} of {steady.Length} steady tracks hold, against {movingHeld} of {moving.Length} moving ones"
        );
    }

    private static bool? Holds(string path)
    {
        if (
            !AnalysisFile.TryRead(StemFileName.AnalysisFor(path), out var analysis)
            || WarpTempoReader.SampleRateOf(path) is not { } rate
            || Readings.Read(path) is not { Bpm: { } bpm }
        )
            return null;

        var transients = analysis.Audio.Transients;

        return SidecarWriter.Holds(
            GridCheck.Against(
                GridCheck.Strongest(transients, rate),
                SidecarWriter.Refined(bpm, transients, rate)
            )
        );
    }
}
