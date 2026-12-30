using Crateside.Core.Merging;
using Crateside.Core.Orchestration;
using Crateside.Core.Orchestration.Edits;
using Crateside.Core.Plans;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Tracks;

namespace Crateside.Core.Playback;

/// <summary>What the player can play of a track: the mix, its added sources on the mix's timeline, then each stem on disk, and the added sources that do not line up (ADR 0094, ADR 0124).</summary>
public sealed class PlayableFiles(
    SourceIndex sources,
    CratesidePaths paths,
    SourceOffsetStore offsets,
    MergePreviews? previews = null,
    SwapOffers? swaps = null
)
{
    public const string MixId = "mix";

    /// <summary>
    /// The mix if it is on disk, the added sources that line up with it in plan order, each stem on
    /// disk, then the added sources that cannot be placed, each under the id the audio endpoint takes.
    /// </summary>
    public IReadOnlyList<PlayableFile> Of(TrackRow row)
    {
        var mix = MixPathOf(row);
        var added = AddedSourcesOf(row)
            .Select(sample => AddedFile(row, sample, mix is not null))
            .OfType<PlayableFile>()
            .ToList();
        var stems = row
            .Samples.Where(sample => sample.Kind is not StemKind.Source)
            .Select(sample =>
                Resolve(sample.Path) is { } path
                    ? new PlayableFile(Path.GetFileName(sample.Path), sample.Label, path)
                    : null
            )
            .OfType<PlayableFile>()
            .Concat(GuideOf(row));

        return
        [
            .. mix is null
                ? Array.Empty<PlayableFile>()
                : [new PlayableFile(MixId, "Mix", mix, PlayableKind.Mix)],
            .. SwapCandidateOf(row).Where(file => file.IsLinedUp),
            .. added.Where(file => file.IsLinedUp),
            .. stems,
            .. previews?.Of(row.TrackKey) ?? [],
            .. SwapCandidateOf(row).Where(file => !file.IsLinedUp),
            .. added.Where(file => !file.IsLinedUp),
        ];
    }

    /// <summary>
    /// The new file of a swap that is waiting for the user's answer (ADR 0126, rule 2), placed on the
    /// mix's timeline like an aligned added source when it lines up, so it can be heard against the mix.
    /// </summary>
    private IEnumerable<PlayableFile> SwapCandidateOf(TrackRow row) =>
        swaps?.Of(row.TrackKey) is { } offer && File.Exists(offer.NewFilePath)
            ?
            [
                offer.LaneShift is { } shift
                    ? new PlayableFile(
                        SwapOffers.PlayableId,
                        "New file (swap)",
                        offer.NewFilePath,
                        PlayableKind.AddedSource,
                        shift,
                        OffsetWording.Lane(offer.Reading)
                    )
                    : new PlayableFile(
                        SwapOffers.PlayableId,
                        "New file (swap)",
                        offer.NewFilePath,
                        PlayableKind.AddedSource,
                        NotLinedUp: "doesn't line up with the mix"
                    ),
            ]
            : [];

    /// <summary>Whether the audio endpoint may serve this id for the track: <see cref="Knows"/>, a merge preview under review, or a swap's new file waiting for an answer.</summary>
    public bool Serves(TrackRow row, string id) =>
        Knows(row, id)
        || (previews?.Of(row.TrackKey).Any(file => file.Id == id) ?? false)
        || (
            string.Equals(id, SwapOffers.PlayableId, StringComparison.Ordinal)
            && SwapCandidateOf(row).Any()
        );

    /// <summary>The file the player starts on: the mix, else the first lined-up one named Instrumental, else the first lined-up one; never one that is not lined up.</summary>
    public static PlayableFile? DefaultOf(IReadOnlyList<PlayableFile> files) =>
        files.FirstOrDefault(file => file.Kind is PlayableKind.Mix)
        ?? files.FirstOrDefault(file =>
            file.IsLinedUp && file.Name.Contains("Instrumental", StringComparison.OrdinalIgnoreCase)
        )
        ?? files.FirstOrDefault(file => file.IsLinedUp);

    public static bool Knows(TrackRow row, string id) =>
        string.Equals(id, MixId, StringComparison.Ordinal)
        || PlayedByName(row).Any(sample => IsNamed(sample, id))
        || IsGuideNamed(row, id);

    public PlayableFile? Find(TrackRow row, string id) =>
        string.Equals(id, MixId, StringComparison.Ordinal)
            ? MixPathOf(row) is { } mix
                ? new PlayableFile(MixId, "Mix", mix, PlayableKind.Mix)
                : null
            : Of(row)
                .FirstOrDefault(file =>
                    file.Kind is not PlayableKind.Mix
                    && string.Equals(file.Id, id, StringComparison.OrdinalIgnoreCase)
                );

    /// <summary>The upload each of the track's files may have been cut from, the one in use first; an added source's upload is never one of them.</summary>
    public static IReadOnlyList<string> UploadsOf(TrackRow row) =>
        [
            .. row
                .Uploads.Select(upload => upload.TrackKey)
                .Append(row.TrackKey)
                .Where(key => !row.IsAddedSource(key))
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>The track's own mix and nothing else: an added source's file is never it, whether it sits in the working set or was kept (ADR 0124).</summary>
    public string? MixPathOf(TrackRow row) =>
        UploadsOf(row).Select(sources.PathOf).FirstOrDefault(path => path is not null)
        ?? row.Samples.Where(sample =>
                sample is { Kind: StemKind.Source } && !row.IsAddedSource(sample.SourceTrackKey)
            )
            .Select(sample => Resolve(sample.Path))
            .FirstOrDefault(path => path is not null);

    /// <summary>A file's length from its header, in seconds; 0 when it cannot be read.</summary>
    public static double SecondsOf(string path) => Beats.BeatReader.SecondsOf(path);

    /// <summary>Whether this file is the Source sample kept from the mix, which the player plays as <see cref="MixId"/> (ADR 0124).</summary>
    public static bool IsMixCopy(TrackRow row, string path) =>
        row.Samples.Any(sample =>
            sample is { Kind: StemKind.Source }
            && !row.IsAddedSource(sample.SourceTrackKey)
            && string.Equals(sample.Path, path, StringComparison.OrdinalIgnoreCase)
        );

    private static IEnumerable<TrackSample> AddedSourcesOf(TrackRow row) =>
        row
            .Samples.Where(sample =>
                sample is { Kind: StemKind.Source, Path.Length: > 0 }
                && row.IsAddedSource(sample.SourceTrackKey)
            )
            .OrderBy(sample =>
                row.Plan.AddedSources.ToList()
                    .FindIndex(added => added.TrackKey == sample.SourceTrackKey)
            );

    /// <summary>Every sample the endpoint serves by its file name: the stems and the added sources.</summary>
    private static IEnumerable<TrackSample> PlayedByName(TrackRow row) =>
        row.Samples.Where(sample =>
            sample.Kind is not StemKind.Source || row.IsAddedSource(sample.SourceTrackKey)
        );

    private static bool IsGuideNamed(TrackRow row, string id) =>
        row.WarpGuidePath is { Length: > 0 } guide
        && string.Equals(Path.GetFileName(guide), id, StringComparison.OrdinalIgnoreCase);

    /// <summary>The drums warp guide where it is now: in Staging, or kept outside the library once the track is filed (ADR 0046).</summary>
    private IEnumerable<PlayableFile> GuideOf(TrackRow row) =>
        row.WarpGuidePath is { Length: > 0 } guide
        && Resolve(guide, paths.KeptWarpGuides) is { } path
            ? [new PlayableFile(Path.GetFileName(guide), "Drums", path, Status: "warp guide")]
            : [];

    private static bool IsNamed(TrackSample sample, string id) =>
        string.Equals(Path.GetFileName(sample.Path), id, StringComparison.OrdinalIgnoreCase);

    private PlayableFile? AddedFile(TrackRow row, TrackSample sample, bool mixOnDisk)
    {
        if (Resolve(sample.Path) is not { } path)
            return null;

        var id = Path.GetFileName(sample.Path);
        var record = offsets.Of(sample.SourceTrackKey!);

        if (record is null || !record.IsUsableAt(path))
            return new PlayableFile(
                id,
                sample.Label,
                path,
                PlayableKind.AddedSource,
                NotLinedUp: mixOnDisk ? "measuring…" : "not measured: the mix is not on disk"
            );

        return record.Reading switch
        {
            { Verdict: OffsetVerdict.Aligned, Offset: not null } reading => new PlayableFile(
                id,
                sample.Label,
                path,
                PlayableKind.AddedSource,
                (double)reading.Offset.Value / reading.SampleRate,
                OffsetWording.Lane(reading)
            ),
            { Verdict: OffsetVerdict.Edit } => NotLinedUp(
                id,
                sample,
                path,
                "cut differently from the mix"
            ),
            { Verdict: OffsetVerdict.Drift } => NotLinedUp(
                id,
                sample,
                path,
                "runs at another speed"
            ),
            _ => NotLinedUp(id, sample, path, "doesn't line up with the mix"),
        };
    }

    private static PlayableFile NotLinedUp(
        string id,
        TrackSample sample,
        string path,
        string reason
    ) => new(id, sample.Label, path, PlayableKind.AddedSource, NotLinedUp: reason);

    /// <summary>The file where it is now: Live moves a stem from Staging to the library, and the row may not have heard yet.</summary>
    private string? Resolve(string path, params string[] more) =>
        File.Exists(path)
            ? path
            : new[] { paths.StagingFolder, paths.LibraryFolder }
                .Concat(more)
                .Select(folder => Path.Combine(folder, Path.GetFileName(path)))
                .FirstOrDefault(File.Exists);
}

public enum PlayableKind
{
    Mix,
    AddedSource,
    Stem,
}

/// <param name="Id">What the audio endpoint takes: <c>mix</c>, or the file's name.</param>
/// <param name="Name">What the picker calls it.</param>
/// <param name="OffsetSeconds">Where the file's first sample falls on the mix's timeline; 0 for the mix and the stems.</param>
/// <param name="Status">What the picker says beside a file that lines up.</param>
/// <param name="NotLinedUp">Why an added source cannot be placed on the mix's timeline; null when it can.</param>
public sealed record PlayableFile(
    string Id,
    string Name,
    string Path,
    PlayableKind Kind = PlayableKind.Stem,
    double OffsetSeconds = 0,
    string? Status = null,
    string? NotLinedUp = null
)
{
    public bool IsLinedUp => NotLinedUp is null;
}
