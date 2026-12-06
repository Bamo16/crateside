using System.Text.Json.Serialization;
using Crateside.Core.Tracks;

namespace Crateside.Core.Marks;

/// <summary>Every track marked as not fit for measuring detectors, by the video ID the harnesses know it by (ADR 0085).</summary>
public sealed record MeasuringExclusionsView(IReadOnlyList<TrackExclusion> Tracks);

/// <summary>One track's exclusion: all of it, or the stretches given, in seconds of the source file.</summary>
public sealed record TrackExclusion
{
    [JsonPropertyName("videoId")]
    public required string TrackKey { get; init; }

    public required string Song { get; init; }

    public required bool WholeTrack { get; init; }

    /// <summary>Why the whole track is out; null when only stretches are.</summary>
    public string? Reason { get; init; }

    public IReadOnlyList<MeasuringStretch> Stretches { get; init; } = [];
}

/// <summary>What a reading of a track asks, to leave out what is marked not fit for measuring (ADR 0085).</summary>
public interface ITrackExclusions
{
    /// <summary>The mark on the track by its work key; null when it has none.</summary>
    MeasuringExclusion? OfTrack(string trackKey);
}

/// <summary>Reads the exclusions against the rows as last built, which say which tracks a song is.</summary>
public sealed class MeasuringExclusionsReader(
    TracksService tracks,
    MeasuringExclusionStore exclusions
) : ITrackExclusions
{
    public MeasuringExclusion? OfTrack(string trackKey)
    {
        var marked = exclusions.Read();
        var row = tracks.Current?.Rows.FirstOrDefault(row => row.TrackKey == trackKey);

        return (row is null ? null : marked.GetValueOrDefault(row.Song))
            ?? marked.GetValueOrDefault(trackKey);
    }

    /// <summary>One track's mark as the endpoint shows it; not whole and no stretches when it has none.</summary>
    public TrackExclusion Of(TrackRow row) =>
        exclusions.Of(row.Song) is { } exclusion
            ? new TrackExclusion
            {
                TrackKey = row.TrackKey,
                Song = exclusion.Song,
                WholeTrack = exclusion.WholeTrack,
                Reason = exclusion.Reason,
                Stretches = exclusion.Stretches,
            }
            : new TrackExclusion
            {
                TrackKey = row.TrackKey,
                Song = row.Song,
                WholeTrack = false,
            };

    public MeasuringExclusionsView Read()
    {
        var marked = exclusions.Read();

        return new([
            .. (tracks.Current?.Rows ?? [])
                .OrderBy(row => row.TrackKey, StringComparer.Ordinal)
                .Select(row =>
                    marked.TryGetValue(row.Song, out var exclusion)
                        ? new TrackExclusion
                        {
                            TrackKey = row.TrackKey,
                            Song = exclusion.Song,
                            WholeTrack = exclusion.WholeTrack,
                            Reason = exclusion.Reason,
                            Stretches = exclusion.Stretches,
                        }
                        : null
                )
                .OfType<TrackExclusion>(),
        ]);
    }
}
