using AbleKit.Analysis;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.SourceOffsets;

namespace Crateside.Tests.Orchestration.Edits;

public sealed class SwapCarryStoreTests
{
    private const string NewKey = "kvxwWnyc8R0";

    private static readonly DateTimeOffset At = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_carried_clip_start_lands_on_the_new_auto_warps_nearest_bar_line()
    {
        var store = new SwapCarryStore();

        store.Save(NewKey, Pending(clipStartSeconds: 10.01));

        var file = store.ApplyClipStart(NewKey, AutoWarp());

        Assert.Equal(20, file.Clip.LoopStart);
        Assert.Equal(20, file.Clip.HiddenLoopStart);
        Assert.Equal(20, store.Of(NewKey)!.ClipStartBeat);
        Assert.DoesNotContain(SwapCarryStore.ClipStartUnset, store.Of(NewKey)!.Notes);
    }

    [Fact]
    public void A_clip_start_with_no_bar_line_within_a_quarter_beat_is_left_unset_and_says_so()
    {
        var store = new SwapCarryStore();

        store.Save(NewKey, Pending(clipStartSeconds: 10.2));

        var file = store.ApplyClipStart(NewKey, AutoWarp());

        Assert.Equal(0, file.Clip.LoopStart);
        Assert.Null(store.Of(NewKey)!.ClipStartBeat);
        Assert.Single(store.Of(NewKey)!.Notes, SwapCarryStore.ClipStartUnset);
    }

    [Fact]
    public void A_swap_with_nothing_pending_leaves_the_auto_warp_as_it_is()
    {
        var store = new SwapCarryStore();
        var auto = AutoWarp();

        Assert.Same(auto, store.ApplyClipStart(NewKey, auto));
    }

    [Fact]
    public void Settling_a_handoff_that_wrote_no_auto_warp_says_the_clip_start_is_unset()
    {
        var store = new SwapCarryStore();

        store.Save(NewKey, Pending(clipStartSeconds: 10));
        store.Settled(NewKey);

        Assert.False(store.Of(NewKey)!.ClipStartPending);
        Assert.Contains("no auto warp", store.Of(NewKey)!.Notes.Single());
    }

    [Fact]
    public void A_track_keeps_only_its_latest_swap()
    {
        var store = new SwapCarryStore();

        store.Save("old", Pending(clipStartSeconds: 1));
        store.Save(NewKey, Pending(clipStartSeconds: 2));

        Assert.Null(store.Of("old"));
        Assert.Equal(NewKey, store.ForTrack("zZvHa6-d8mw") is { } kept ? NewKey : null);
    }

    private static CarriedSwap Pending(double clipStartSeconds) =>
        new(
            "zZvHa6-d8mw",
            CarryKind.ClipStartOnly,
            clipStartSeconds,
            ClipStartPending: true,
            ClipStartBeat: null,
            [],
            At
        );

    /// <summary>120 BPM from beat 0 at 0 s: a 4/4 bar is 2 s.</summary>
    private static AnalysisFile AutoWarp() =>
        new()
        {
            Audio = AudioAnalysis.FromSamples([.. Enumerable.Repeat(0.5f, 44_100)], 1, [], 3),
            Warp = new Warp { Markers = [new(0, 0), new(60, 120)], TimeSignature = new(4, 4) },
            Clip = new Clip { LoopEnd = 100, LoopOn = false },
            IsDefaultClipSaved = true,
        };
}
