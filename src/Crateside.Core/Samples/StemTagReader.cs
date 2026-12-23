using System.Collections.Concurrent;
using System.Text.Json.Serialization;

namespace Crateside.Core.Samples;

/// <summary>
/// Reads a stem's tags off disk with TagLibSharp, and again only when the file's size or modified
/// time moves.
/// </summary>
public static class StemTagReader
{
    private static readonly ConcurrentDictionary<string, Entry> Cache = new(StringComparer.Ordinal);

    private static volatile bool _changed;

    /// <summary>Takes in the tags <see cref="Save"/> kept; each is used only while its file still has the size and time it was read at.</summary>
    public static void Load(string file)
    {
        if (StemTagJsonContext.Default.StemTagFile.ReadFileOrDefault(file) is not { } kept)
            return;

        foreach (var saved in kept.Entries)
        {
            // Saved before the year was read: left to be read from the file.
            if (saved.Year is not { } year)
                continue;

            Cache.TryAdd(
                saved.Path,
                new Entry(
                    (saved.Length, saved.Written),
                    new StemTags
                    {
                        Path = saved.Path,
                        Title = saved.Title,
                        Artist = saved.Artist,
                        Duration = saved.Duration,
                        Year = year is 0 ? null : year,
                        Provenance = StemProvenance.Parse(saved.Comment),
                    },
                    saved.Comment
                )
            );
        }
    }

    /// <summary>Writes the tags read since the last save, leaving out files that are gone.</summary>
    public static void Save(string file)
    {
        if (!_changed)
            return;

        _changed = false;

        var entries = Cache
            .Where(pair => File.Exists(pair.Key))
            .Select(pair => new StemTagRecord(
                pair.Key,
                pair.Value.Stamp.Length,
                pair.Value.Stamp.Written,
                pair.Value.Tags.Title,
                pair.Value.Tags.Artist,
                pair.Value.Tags.Duration,
                pair.Value.Comment,
                pair.Value.Tags.Year ?? 0
            ))
            .ToList();

        try
        {
            StemTagJsonContext.Default.StemTagFile.WriteFile(file, new StemTagFile(entries));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _changed = true;
        }
    }

    /// <summary>The audio files under <paramref name="root"/> whose tags name this upload.</summary>
    public static IReadOnlyList<string> FilesCutFrom(string root, string trackKey) =>
        Directory.Exists(root)
            ?
            [
                .. Directory
                    .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                    .Where(SampleFiles.IsAudio)
                    .Where(path => Read(path)?.Provenance?.SourceTrackKey == trackKey),
            ]
            : [];

    /// <summary>The audio files under <paramref name="root"/> cut from each of these uploads, in one walk of the folder.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> FilesCutFrom(
        string root,
        IReadOnlySet<string> trackKeys
    ) =>
        Directory.Exists(root)
            ? new DirectoryInfo(root)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(file => SampleFiles.IsAudio(file.FullName))
                .Select(file => (file.FullName, Tags: Read(file)))
                .Where(file =>
                    file is { Tags.Provenance.SourceTrackKey: { } key } && trackKeys.Contains(key)
                )
                .GroupBy(file => file.Tags!.Provenance!.SourceTrackKey!)
                .ToDictionary(
                    group => group.Key,
                    IReadOnlyList<string> (group) => [.. group.Select(file => file.FullName)]
                )
            : [];

    /// <summary>The tags crateside needs from a stem file; null if it is unreadable or unsupported.</summary>
    public static StemTags? Read(string path) => Read(path, new FileInfo(path));

    /// <summary>Reads from a file an enumeration returned, whose size and time that enumeration already holds.</summary>
    public static StemTags? Read(FileInfo file) => Read(file.FullName, file);

    private static StemTags? Read(string path, FileInfo file)
    {
        if (!file.Exists)
            return null;

        var stamp = (file.Length, file.LastWriteTimeUtc);

        if (Cache.TryGetValue(path, out var entry) && entry.Stamp == stamp)
            return entry.Tags;

        // A failed read is not kept: a file mid-write fails once and reads when it is done.
        var (tags, comment) = ReadFromDisk(path);

        if (tags is null)
            return null;

        Cache[path] = new Entry(stamp, tags, comment);
        _changed = true;

        return tags;
    }

    /// <summary>The preset the stem was cut with: its provenance's, else its file name's.</summary>
    // A kept source's name can hold a parenthetical that is not a preset, so an older stem's comment
    // that names none yields to its file name only where the name says Vocal or Instrumental.
    public static string? PresetOf(string path) =>
        Read(path)?.Provenance is { } provenance
            ? provenance.Preset
                ?? (
                    StemFileName.PresetOf(path) is { } named
                    && (
                        named.StartsWith("Vocal - ", StringComparison.Ordinal)
                        || named.StartsWith("Instrumental - ", StringComparison.Ordinal)
                    )
                        ? named
                        : null
                )
            : StemFileName.PresetOf(path);

    private static (StemTags? Tags, string? Comment) ReadFromDisk(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);

            var comment = CommentOf(file);

            return (
                new StemTags
                {
                    Path = path,
                    Title = NullIfBlank(file.Tag.Title),
                    Artist = NullIfBlank(file.Tag.FirstPerformer),
                    Duration =
                        file.Properties.Duration > TimeSpan.Zero ? file.Properties.Duration : null,
                    Year = file.Tag.Year > 0 ? (int)file.Tag.Year : null,
                    Provenance = StemProvenance.Parse(comment),
                },
                comment
            );
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    // Early stemforge runs wrote the provenance to DESCRIPTION, which TagLib does not map to Comment.
    private static string? CommentOf(TagLib.File file) =>
        file.Tag.Comment is { Length: > 0 } comment ? comment
        : file.GetTag(TagLib.TagTypes.Xiph) is TagLib.Ogg.XiphComment xiph
            ? xiph.GetFirstField("DESCRIPTION")
        : null;

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed record Entry(
        (long Length, DateTime Written) Stamp,
        StemTags Tags,
        string? Comment
    );
}

/// <summary>What crateside reads off a single stem file.</summary>
public sealed record StemTags
{
    public required string Path { get; init; }
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public TimeSpan? Duration { get; init; }
    public int? Year { get; init; }

    /// <summary>Null when the stem carries no StemForge provenance comment.</summary>
    public StemProvenance? Provenance { get; init; }

    /// <summary>The ledger join key, or null when this stem cannot be joined.</summary>
    public string? SourceTrackKey => Provenance?.SourceTrackKey;
}

internal sealed record StemTagRecord(
    string Path,
    long Length,
    DateTime Written,
    string? Title,
    string? Artist,
    TimeSpan? Duration,
    string? Comment,
    int? Year = null
);

internal sealed record StemTagFile(List<StemTagRecord> Entries);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(StemTagFile))]
internal sealed partial class StemTagJsonContext : JsonSerializerContext { }
