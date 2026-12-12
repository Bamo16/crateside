using System.Text.Json.Serialization;
using AbleKit.Analysis;
using Crateside.Core.SourceOffsets;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>
/// What a swap carried of the user's warp onto the new file, kept until the new stems are handed
/// off and shown on the track afterwards (ADR 0126).
/// </summary>
/// <param name="TrackKey">The track the swap was made on.</param>
/// <param name="Kind">What of the warp was carried.</param>
/// <param name="ClipStartSeconds">The clip start's moment in the new file, before it takes a bar line; null when it did not carry.</param>
/// <param name="ClipStartPending">Whether the new auto warp, not yet written, is still owed the clip start.</param>
/// <param name="ClipStartBeat">The bar line the clip start took; null while pending, or when it was left unset.</param>
/// <param name="Notes">What was not carried and why, said for the page.</param>
public sealed record CarriedSwap(
    string TrackKey,
    CarryKind Kind,
    double? ClipStartSeconds,
    bool ClipStartPending,
    double? ClipStartBeat,
    IReadOnlyList<string> Notes,
    DateTimeOffset At
);

/// <summary>The carries of swaps, by the upload the new stems are cut from (<c>swap-carries.json</c>).</summary>
public sealed class SwapCarryStore
{
    private readonly Lock _lock = new();
    private readonly string? _path;
    private readonly Dictionary<string, CarriedSwap> _entries;

    public SwapCarryStore(CratesidePaths paths)
        : this(paths.SwapCarriesFile) { }

    internal SwapCarryStore(string? path = null)
    {
        _path = path;
        _entries = new(
            path is not null
            && SwapCarriesJsonContext.Default.DictionaryStringCarriedSwap.ReadFileOrDefault(path)
                is { } entries
                ? entries
                : [],
            StringComparer.Ordinal
        );
    }

    /// <summary>The carry of the swap whose new upload is <paramref name="newTrackKey"/>.</summary>
    public CarriedSwap? Of(string newTrackKey)
    {
        lock (_lock)
        {
            return _entries.GetValueOrDefault(newTrackKey);
        }
    }

    /// <summary>The latest carry made on a track, by the upload its stems are cut from.</summary>
    public CarriedSwap? ForTrack(string trackKey)
    {
        lock (_lock)
        {
            return _entries.Values.Where(entry => entry.TrackKey == trackKey).MaxBy(e => e.At);
        }
    }

    public void Save(string newTrackKey, CarriedSwap carried)
    {
        lock (_lock)
        {
            // One swap's note per track: the next replaces the last.
            foreach (
                var key in _entries
                    .Where(entry => entry.Value.TrackKey == carried.TrackKey)
                    .Select(entry => entry.Key)
                    .ToList()
            )
                _entries.Remove(key);

            _entries[newTrackKey] = carried;
            Write();
        }
    }

    /// <summary>
    /// Puts the carried clip start on the auto warp just made for the new file: the bar line
    /// nearest its moment, or none when no bar line lies within a quarter beat (ADR 0126, rule 6).
    /// A file the swap owes nothing is returned as it is.
    /// </summary>
    public AnalysisFile ApplyClipStart(string newTrackKey, AnalysisFile autoWarp)
    {
        lock (_lock)
        {
            if (
                !_entries.TryGetValue(newTrackKey, out var carried)
                || carried is not { ClipStartPending: true, ClipStartSeconds: { } seconds }
            )
                return autoWarp;

            var beat = SwapCarry.SnapToBar(autoWarp.Warp, seconds);
            var notes =
                beat is null && !carried.Notes.Contains(ClipStartUnset)
                    ? [.. carried.Notes, ClipStartUnset]
                    : carried.Notes;

            _entries[newTrackKey] = carried with { ClipStartBeat = beat, Notes = notes };
            Write();

            return beat is { } line
                ? autoWarp with
                {
                    Clip = autoWarp.Clip with { LoopStart = line, HiddenLoopStart = line },
                }
                : autoWarp;
        }
    }

    /// <summary>Said on the page when a carried clip start finds no bar line of the new grid near it.</summary>
    public const string ClipStartUnset =
        "The clip start is left unset: the new file's auto warp disagrees about where the bars are.";

    /// <summary>Marks the pending clip start done once the new stems are handed off, whichever way it went.</summary>
    public void Settled(string newTrackKey)
    {
        lock (_lock)
        {
            if (
                _entries.TryGetValue(newTrackKey, out var carried)
                && carried is { ClipStartPending: true }
            )
            {
                // An auto warp that took the clip start (or found no bar line for it) has said so already.
                if (carried.ClipStartBeat is not null || carried.Notes.Contains(ClipStartUnset))
                {
                    _entries[newTrackKey] = carried with { ClipStartPending = false };
                    Write();

                    return;
                }

                _entries[newTrackKey] = carried with
                {
                    ClipStartPending = false,
                    Notes =
                    [
                        .. carried.Notes,
                        "The clip start is left unset: the new stems got no auto warp to put it on.",
                    ],
                };
                Write();
            }
        }
    }

    private void Write()
    {
        if (_path is not null)
            SwapCarriesJsonContext.Default.DictionaryStringCarriedSwap.WriteFile(_path, _entries);
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true
)]
[JsonSerializable(typeof(Dictionary<string, CarriedSwap>))]
internal sealed partial class SwapCarriesJsonContext : JsonSerializerContext { }
