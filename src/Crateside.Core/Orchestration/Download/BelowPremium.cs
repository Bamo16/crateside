using Crateside.Core.Ledger;
using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.Staging;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Download;

/// <summary>One upload whose files are below Premium, and what bringing it up would replace.</summary>
public sealed record BelowPremiumUpload
{
    public required string VideoId { get; init; }

    /// <summary>The track the upload belongs to, which is another video ID after a swap.</summary>
    public required string TrackKey { get; init; }

    public required string Title { get; init; }

    /// <summary>The download held in the working set, which the new one takes the place of.</summary>
    public string? HeldSource { get; init; }

    /// <summary>Its stems and kept sources that are not Premium.</summary>
    public required IReadOnlyList<StemOnDisk> Files { get; init; }

    public bool InLibrary { get; init; }

    /// <summary>The format the download or else a file records, for what is said of a track below.</summary>
    public string? FormatId { get; init; }

    public IReadOnlyList<StemOnDisk> Stems => [.. Files.Where(file => !file.IsVerbatimSource)];

    /// <summary>The presets and drum guide to cut again, by the names the files carry.</summary>
    public (IReadOnlyList<string> Presets, bool Guide) Cut()
    {
        var names = Stems.Select(BelowPremium.PresetOf).OfType<string>().ToArray();

        return (
            [
                .. names
                    .Where(name => !StagedFile.IsWarpGuidePreset(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase),
            ],
            names.Any(StagedFile.IsWarpGuidePreset)
        );
    }

    /// <summary>The GPU passes and time, by the estimate the song page shows.</summary>
    public (int Passes, TimeSpan Time) Estimate()
    {
        var (presets, guide) = Cut();
        var recipe = new SeparationRecipe { Presets = presets, ExtractDrums = guide };

        return recipe.Passes is 0 ? (0, TimeSpan.Zero) : (recipe.Passes, recipe.Estimate);
    }
}

/// <summary>Finds the uploads below Premium: a recorded format other than 141 or 774, or a download that said so.</summary>
public sealed class BelowPremium(
    LedgerStore store,
    TrackInstructionStore instructions,
    WorkingSet workingSet,
    CratesidePaths paths
)
{
    public static string? PresetOf(StemOnDisk file) =>
        file.Preset ?? StemTagReader.PresetOf(file.Path);

    // A drum model run by hand (a DrumSep kick or snare) names its model alone, and a guide cut again
    // is not what it holds; a guide's preset starts with "Drums".
    private static bool IsHandSplit(StemOnDisk file) =>
        StagedFile.IsWarpGuidePreset(file.Preset)
        && !file.Preset!.StartsWith("Drums", StringComparison.OrdinalIgnoreCase);

    /// <param name="withoutPremium">Uploads found to have no Premium, which are left out.</param>
    public IReadOnlyList<BelowPremiumUpload> Scan(IReadOnlySet<string> withoutPremium) =>
        Scan(withoutPremium, only: null);

    /// <summary>
    /// One upload's download and files not yet Premium, whether or not it still counts as below: once
    /// the new download is in, nothing else may say that its stems are owed.
    /// </summary>
    public BelowPremiumUpload? Of(string videoId) =>
        Scan(new HashSet<string>(), videoId).FirstOrDefault();

    private IReadOnlyList<BelowPremiumUpload> Scan(
        IReadOnlySet<string> withoutPremium,
        string? only
    )
    {
        var ledger = store.Read();
        var onDisk = ProcessedTracks
            .Scan(
                ledger,
                [
                    paths.StagingFolder,
                    paths.LibraryFolder,
                    paths.StemsKeyIdentified,
                    paths.StemsUnresolvedKey,
                ]
            )
            .StemsByTrackKey;
        var stated = instructions.Read();
        var added = stated
            .SelectMany(track => track.Plan?.AddedSources ?? [])
            .Select(source => source.TrackKey)
            .ToHashSet(StringComparer.Ordinal);
        var swappedTo = stated
            .Select(track =>
                (
                    track.TrackKey,
                    Upload: YouTubeUrl.TryGetVideoId(track.SourceUrl, out var id) ? id : null
                )
            )
            .Where(track => track.Upload is not null && track.Upload != track.TrackKey)
            .GroupBy(track => track.Upload!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().TrackKey);
        var held = Held();

        return
        [
            .. onDisk
                .Keys.Union(held.Keys, StringComparer.Ordinal)
                .Where(upload =>
                    (only is null || upload == only)
                    && TrackKeys.IsVideoId(upload)
                    && !added.Contains(upload)
                    && !withoutPremium.Contains(upload)
                )
                .Select(upload =>
                    Read(
                        upload,
                        swappedTo.GetValueOrDefault(upload, upload),
                        onDisk.GetValueOrDefault(upload) ?? [],
                        held.GetValueOrDefault(upload),
                        ledger,
                        onlyBelow: only is null
                    )
                )
                .OfType<BelowPremiumUpload>()
                .OrderBy(upload => upload.Title, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>The download the working set holds of each upload; never an imported file.</summary>
    private Dictionary<string, (string Path, string Folder)> Held()
    {
        var held = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

        foreach (var key in workingSet.TrackKeys)
            if (
                workingSet.TryGetSource(key, out var path)
                && path.StartsWith(paths.WorkingFolder, StringComparison.OrdinalIgnoreCase)
            )
                held[StemTagReader.Read(path)?.SourceTrackKey ?? key] = (path, key);

        return held;
    }

    private BelowPremiumUpload? Read(
        string upload,
        string trackKey,
        IReadOnlyList<StemOnDisk> files,
        (string Path, string Folder) held,
        KeyLedger ledger,
        bool onlyBelow
    )
    {
        var acquisition = workingSet.AcquisitionFor(held.Folder ?? upload);

        if (
            onlyBelow
            && acquisition
                is { NothingFetched: true }
                    or {
                        PremiumStatus: PremiumStatus.NoPremiumLadder
                            or PremiumStatus.SourceHasNoPremiumAudio
                    }
        )
            return null;

        var ours = files
            .Where(file => !file.IsAdopted && !IsHandSplit(file))
            .DistinctBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var heldPremium = held.Path is null
            ? null
            : StemTagReader.Read(held.Path)?.Provenance?.IsPremium;
        var saidSo =
            heldPremium is not true
            && acquisition
                is {
                    IsPremium: false,
                    PremiumStatus: not (
                        PremiumStatus.Unreported
                        or PremiumStatus.NotApplicable
                        or PremiumStatus.Premium
                    )
                };

        if (
            onlyBelow
                ? heldPremium is not false && !saidSo && !ours.Any(file => file.IsPremium is false)
                : held.Path is null && ours.Length is 0
        )
            return null;

        return new BelowPremiumUpload
        {
            VideoId = upload,
            TrackKey = trackKey,
            Title =
                ledger.SongFor(trackKey)
                ?? Path.GetFileNameWithoutExtension(held.Path ?? ours.FirstOrDefault()?.Path)
                ?? upload,
            HeldSource = held.Path,
            FormatId =
                ours.FirstOrDefault(file => file.IsPremium is false)?.FormatId
                ?? (held.Path is null ? null : StemTagReader.Read(held.Path)?.Provenance?.FormatId),
            Files = [.. ours.Where(file => file.IsPremium is not true)],
            InLibrary = ours.Any(file =>
                file.Root.Equals(paths.LibraryFolder, StringComparison.OrdinalIgnoreCase)
            ),
        };
    }
}
