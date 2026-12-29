using AbleKit.Tags;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Plans;
using Crateside.Core.Warps;

namespace Crateside.Core.Tracks;

/// <summary>What is read off a track's sample files: their presets, Ableton's tags, tempo, beats and warps.</summary>
public sealed record SampleReadings
{
    public static SampleReadings None { get; } = new();

    public PresetCatalog Presets { get; init; } = PresetCatalog.Empty;

    public FolderInfo? LibraryTags { get; init; }

    /// <summary>The library's tag store, which alone records a keyword taken off.</summary>
    public FolderInfo? LibraryStore { get; init; }

    public Func<string, WarpTempo?>? TempoOf { get; init; }

    public Func<string?, string, BeatReading?>? BeatsOf { get; init; }

    /// <summary>beatdetect's reading of a track's source alone, whether or not it has stems.</summary>
    public Func<string, BeatReading?>? FullMixBeatsOf { get; init; }

    public Func<string, WrittenWarp?>? WrittenWarp { get; init; }

    /// <summary>The integrated loudness kept for a file, or null when none is.</summary>
    public Func<string, double?>? LufsOf { get; init; }

    /// <summary>Whether an added source's measurement refuses it, so it is warped by hand (ADR 0111).</summary>
    public Func<string, bool>? IsSourceRefused { get; init; }

    /// <summary>The tracks the action log says the app moved to the library, whatever sits there now (#219).</summary>
    public IReadOnlySet<string>? MovedToLibrary { get; init; }
}
