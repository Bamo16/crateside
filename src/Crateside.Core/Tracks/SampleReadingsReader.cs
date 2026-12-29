using AbleKit.Tags;
using Crateside.Core.Ableton;
using Crateside.Core.Beats;
using Crateside.Core.Loudness;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Warps;

namespace Crateside.Core.Tracks;

public sealed class SampleReadingsReader(
    PresetCatalogReader presets,
    FileIndexReader fileIndex,
    CratesidePaths paths,
    WarpTempoReader warpTempos,
    BeatReader beats,
    WrittenWarps written,
    LoudnessReader? loudness = null,
    SourceOffsetStore? offsets = null,
    ActionLog? actions = null,
    FolderInfoReader? folderInfo = null
)
{
    public async Task<SampleReadings> ReadAsync(CancellationToken ct = default)
    {
        var (readFor, readSource) = beats.ReadPass([
            .. FilesUnder(paths.LibraryFolder, SearchOption.AllDirectories),
            .. FilesUnder(paths.StagingFolder, SearchOption.TopDirectoryOnly),
        ]);

        return new()
        {
            Presets = await presets.ReadAsync(ct),
            LibraryTags = AbletonReads.TagsOrEmpty(fileIndex.Read, paths.LibraryFolder),
            LibraryStore = folderInfo is null
                ? null
                : AbletonReads.TagsOrEmpty(folderInfo.Read, paths.LibraryFolder),
            TempoOf = warpTempos.Read,
            BeatsOf = readFor,
            FullMixBeatsOf = readSource,
            WrittenWarp = written.Of,
            LufsOf = loudness is null ? null : path => loudness.Read(path)?.IntegratedLufs,
            IsSourceRefused = offsets is null ? null : offsets.IsRefused,
            MovedToLibrary = actions
                ?.All()
                .Where(action => action.Kind is UserActionKind.MovedToLibrary)
                .Select(action => action.TrackKey)
                .ToHashSet(StringComparer.Ordinal),
        };
    }

    private static IEnumerable<FileInfo> FilesUnder(string folder, SearchOption option) =>
        Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", option) : [];
}
