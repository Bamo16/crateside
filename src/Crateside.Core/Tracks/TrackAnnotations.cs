using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Imports;
using Crateside.Core.Marks;
using Crateside.Core.MusicBrainz;
using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Core.Tracks;

/// <summary>What is recorded about a track beyond its files, which a row carries alongside them.</summary>
public sealed record TrackAnnotations
{
    public static TrackAnnotations None { get; } = new();

    public IReadOnlyDictionary<string, ResolvedName> ResolvedNames { get; init; } =
        new Dictionary<string, ResolvedName>();

    /// <summary>How each retained download turned out, by video ID — what a row is parked over.</summary>
    public IReadOnlyDictionary<string, Acquisition> Acquisitions { get; init; } =
        new Dictionary<string, Acquisition>();

    /// <summary>What the source of a track not taken from the playlist said about its release, by track key.</summary>
    public IReadOnlyDictionary<string, Release> Releases { get; init; } =
        new Dictionary<string, Release>();

    /// <summary>What MusicBrainz said about each track's release, by track key (ADR 0118).</summary>
    public IReadOnlyDictionary<string, ReleaseFill> ReleaseFills { get; init; } =
        new Dictionary<string, ReleaseFill>();

    /// <summary>The years each track's files were given other than by the user, by source (ADR 0118).</summary>
    public IReadOnlyDictionary<string, TrackYears> TrackYears { get; init; } =
        new Dictionary<string, TrackYears>();

    /// <summary>The artist and title a file's own tags give, by track key.</summary>
    public IReadOnlyDictionary<string, TagNames> TagNames { get; init; } =
        new Dictionary<string, TagNames>();

    public IReadOnlyList<Deletion> Deletions { get; init; } = [];

    public IReadOnlyDictionary<string, GenreRecord> Genres { get; init; } =
        new Dictionary<string, GenreRecord>();

    public IReadOnlyDictionary<string, FamiliarityRecord> Familiarity { get; init; } =
        new Dictionary<string, FamiliarityRecord>();

    public IReadOnlyDictionary<string, TrackMarkRecord> Marks { get; init; } =
        new Dictionary<string, TrackMarkRecord>();

    /// <summary>Track keys whose plan LRCLIB's instrumental mark set (ADR 0117).</summary>
    public IReadOnlySet<string> LrclibInstrumental { get; init; } = new HashSet<string>();
}

/// <summary>What a file's own tags call the track.</summary>
public sealed record TagNames(string? Artist, string? Title);
