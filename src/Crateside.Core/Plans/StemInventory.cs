using System.Text.Json.Serialization;
using Crateside.Core.Samples;
using Crateside.Core.Staging;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Plans;

/// <summary>
/// What a track already has, read off disk on every read and said in the vocabulary the plan
/// speaks.
/// </summary>
public sealed record StemInventory
{
    public static StemInventory Empty { get; } = new() { Files = [] };

    /// <summary>Every file of this track, with what each one is.</summary>
    public required IReadOnlyList<ClassifiedStem> Files { get; init; }

    /// <summary>
    /// Read against a catalog that could say which preset each file is. When false, the whole plan
    /// looks missing and must not be believed.
    /// </summary>
    public bool IsClassified { get; init; }

    /// <summary>The presets this track already has a file for.</summary>
    public IReadOnlySet<string> Presets =>
        Files
            .Select(file => file.PresetId)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The source track is on disk as a sample in its own right.</summary>
    public bool HasSource => Files.Any(file => file.Kind is StemKind.Source);

    /// <summary>
    /// The track's own mix is on disk as a sample. An added source's file is a Source too, and is
    /// not it: counting it left Keep as Source with nothing owed and nothing queued (#232).
    /// </summary>
    public bool HasOwnSource(StemPlan plan) =>
        Files.Any(file =>
            file.Kind is StemKind.Source && !plan.AddedSources.Any(added => IsFrom(file, added))
        );

    /// <summary>A file of the track has reached the library, or the action log says the app moved one there, so its warping is done.</summary>
    public bool IsFinished { get; init; }

    /// <summary>A warp guide is on disk, so a re-cut need not make another (ADR 0018).</summary>
    public bool HasWarpGuide => Files.Any(file => file.Kind is StemKind.WarpGuide);

    /// <summary>The root a file is in once it is in the library, so its warping is done.</summary>
    public string? LibraryRoot { get; init; }

    /// <summary>
    /// The track's own guide is on disk. One cut from an added source is not it, or an added
    /// source's guide would stand in for the guide of the audio the stems came from.
    /// </summary>
    public bool HasOwnWarpGuide(StemPlan plan) =>
        Files.Any(file =>
            file.Kind is StemKind.WarpGuide && !plan.AddedSources.Any(added => IsFrom(file, added))
        );

    /// <summary>Whether an added source's measurement refuses it; null when nothing is known, so no guide is owed.</summary>
    [JsonIgnore]
    public Func<string, bool>? IsRefused { get; init; }

    /// <summary>
    /// The drums guides an added source owes: a staged, instrumental source file with no guide of
    /// its own yet, whose measurement refuses it, so it is warped by hand (ADR 0111, rule 28). One
    /// aligned or not yet measured owes none; a source already in the library is warped and owes none (ADR 0103).
    /// </summary>
    public IReadOnlyList<AddedGuide> GuidesOwed(StemPlan plan) =>
        [
            .. plan
                .AddedSources.Where(added =>
                    added is { Type: SampleType.Instrumental }
                    && IsRefused?.Invoke(added.TrackKey) is true
                    && !Files.Any(file => file.Kind is StemKind.WarpGuide && IsFrom(file, added))
                )
                .Select(added =>
                    Files.FirstOrDefault(file =>
                        file.Kind is StemKind.Source
                        && IsFrom(file, added)
                        && !file.File.Root.Equals(LibraryRoot, StringComparison.OrdinalIgnoreCase)
                    )
                        is { } source
                        ? new AddedGuide(source.File.Path, added.Label)
                        : null
                )
                .OfType<AddedGuide>(),
        ];

    private static bool IsFrom(ClassifiedStem file, AddedSource added) =>
        added.TrackKey.Equals(file.File.SourceTrackKey, StringComparison.Ordinal);

    /// <summary>
    /// Files carrying a preset the separator no longer offers, which can be removed but never
    /// asked for again.
    /// </summary>
    public IReadOnlyList<ClassifiedStem> Unrecognized =>
        [.. Files.Where(file => file.Kind is StemKind.Unrecognized)];

    /// <summary>
    /// What <paramref name="wanted"/> asks for that is not here yet; a preset on disk is never cut
    /// again (ADR 0027).
    /// </summary>
    public StemPlan Shortfall(StemPlan wanted) =>
        new()
        {
            Presets = [.. wanted.Presets.Where(preset => !Presets.Contains(preset))],
            KeepSource = wanted.KeepSource && !HasOwnSource(wanted),
        };

    /// <summary>
    /// Whether an added source has been fetched, matched on the upload, which a rename cannot
    /// change, and on the label only without provenance.
    /// </summary>
    public bool Has(AddedSource added) =>
        Files.Any(file =>
            file.Kind is StemKind.Source
            && (
                file.File.SourceTrackKey is { } upload
                    ? upload.Equals(added.TrackKey, StringComparison.Ordinal)
                    : added.Label.Equals(file.DisplayName, StringComparison.OrdinalIgnoreCase)
            )
        );

    /// <summary>
    /// The files <paramref name="wanted"/> no longer asks for, which a re-cut removes. Never the
    /// warp guide, which is not the plan's to drop.
    /// </summary>
    /// <param name="stored">
    /// The plan the track currently has, the only thing that says which files were added sources.
    /// </param>
    public IReadOnlyList<ClassifiedStem> Superseded(StemPlan wanted, StemPlan? stored = null) =>
        [
            .. Files.Where(file =>
                file switch
                {
                    { Kind: StemKind.Preset, PresetId: { } preset } => !wanted.Presets.Contains(
                        preset,
                        StringComparer.OrdinalIgnoreCase
                    ),
                    // The label is the only handle on an adopted sample: nothing can re-make it,
                    // so dropping it from the plan is the only way it ever goes.
                    { Kind: StemKind.Adopted, DisplayName: { } label } =>
                        !wanted.AdoptedSamples.Any(adopted =>
                            adopted.Label.Equals(label, StringComparison.OrdinalIgnoreCase)
                        ),
                    { Kind: StemKind.Source } => IsDropped(file, wanted, stored ?? wanted),
                    _ => false,
                }
            ),
        ];

    /// <summary>
    /// Matched on the upload, never the label: a source download whose title ends in brackets
    /// reads as labeled.
    /// </summary>
    private static bool IsDropped(ClassifiedStem file, StemPlan wanted, StemPlan stored) =>
        file.File.SourceTrackKey is { } upload
        && stored.AddedSources.Any(added => added.TrackKey.Equals(upload, StringComparison.Ordinal))
            ? !wanted.AddedSources.Any(added =>
                added.TrackKey.Equals(upload, StringComparison.Ordinal)
            )
            : !wanted.KeepSource;

    /// <summary>Reads a track's files back as presets, a source, and a guide.</summary>
    public static StemInventory Of(
        IEnumerable<StemOnDisk> files,
        PresetCatalog catalog,
        string? finishedRoot = null,
        Func<string, bool>? isRefused = null,
        bool movedToLibrary = false
    )
    {
        var classified = files.Select(file => ClassifiedStem.Of(file, catalog)).ToList();

        return new()
        {
            Files = classified,
            IsClassified = !catalog.IsEmpty,
            LibraryRoot = finishedRoot,
            IsRefused = isRefused,
            // The action log's word counts too: files the user moved back out of the library by hand
            // (added sources, say) are still a track whose warping is done (#219).
            IsFinished =
                movedToLibrary
                || finishedRoot is not null
                    && classified.Any(file =>
                        file.File.Root.Equals(finishedRoot, StringComparison.OrdinalIgnoreCase)
                    ),
        };
    }
}

/// <summary>One of a track's files, and what it is to the plan.</summary>
public sealed record ClassifiedStem
{
    public required StemOnDisk File { get; init; }

    public required StemKind Kind { get; init; }

    /// <summary>What the plan would ask for to make this file, or null when it cannot ask.</summary>
    public string? PresetId { get; init; }

    /// <summary>What the separator called it, the user's label, or null for a source download.</summary>
    public string? DisplayName => File.Label ?? File.Preset ?? StemFileName.PresetOf(File.Path);

    /// <summary>
    /// What one file is, from its provenance first; the filename is asked only when that carries
    /// no preset, and only an exact catalog match counts.
    /// </summary>
    public static ClassifiedStem Of(StemOnDisk file, PresetCatalog catalog) =>
        file switch
        {
            // Before the catalog is consulted: an adopted sample carries a label of the user's
            // choosing, which nothing can be asked to make again (ADR 0022).
            { IsAdopted: true } => new() { File = file, Kind = StemKind.Adopted },
            { Preset: { } guide } when StagedFile.IsWarpGuidePreset(guide) => new()
            {
                File = file,
                Kind = StemKind.WarpGuide,
            },
            { Preset: { } written } => catalog.TryGetId(written, out var id)
                ? new()
                {
                    File = file,
                    Kind = StemKind.Preset,
                    PresetId = id,
                }
                : new() { File = file, Kind = StemKind.Unrecognized },
            _ when catalog.TryGetId(StemFileName.PresetOf(file.Path), out var named) => new()
            {
                File = file,
                Kind = StemKind.Preset,
                PresetId = named,
            },
            _ => new() { File = file, Kind = StemKind.Source },
        };
}

/// <summary>What a file on disk is to the plan.</summary>
public enum StemKind
{
    /// <summary>A stem the plan can ask for again by name.</summary>
    Preset,

    /// <summary>The download itself, kept whole — a sample and no kind of stem (ADR 0004).</summary>
    Source,

    /// <summary>The drums, made to place markers on and kept outside Ableton once the track is filed (ADR 0046).</summary>
    WarpGuide,

    /// <summary>A stem carrying a preset the separator no longer offers.</summary>
    Unrecognized,

    /// <summary>A file crateside took into the track rather than made (ADR 0022).</summary>
    Adopted,
}

/// <summary>A staged added source whose drums are to be cut, and what the user calls it.</summary>
public sealed record AddedGuide(string FilePath, string Label);
