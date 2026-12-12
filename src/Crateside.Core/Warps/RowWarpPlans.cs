using Crateside.Core.Plans;
using Crateside.Core.Samples;
using Crateside.Core.SourceOffsets;
using Crateside.Core.Tracks;

namespace Crateside.Core.Warps;

/// <summary>
/// What the warp view reads of a track before a save: its lanes, the added sources, and the plan a
/// save would follow. The warp view and the API's warp action both take it from here.
/// </summary>
public sealed class RowWarpPlans(
    StemWarpReader reader,
    WarpEditor editor,
    SourceOffsetStore offsets,
    CratesidePaths paths
)
{
    /// <summary>The added sources among the track's samples, with the kind each was added as.</summary>
    public static IReadOnlyList<AddedSourceFile> AddedFiles(TrackRow row) =>
        [
            .. row
                .Samples.Where(sample =>
                    sample
                        is { Kind: StemKind.Source, Path: { Length: > 0 }, SourceTrackKey: { } key }
                    && row.IsAddedSource(key)
                )
                .Select(sample => new AddedSourceFile(
                    sample.Path,
                    sample.SourceTrackKey!,
                    sample.Label,
                    row.Plan.AddedSources.FirstOrDefault(added =>
                        added.TrackKey.Equals(sample.SourceTrackKey, StringComparison.Ordinal)
                    )?.Type
                )),
        ];

    /// <summary>The track's lanes as the warp view draws them, and the mix lane when no stem holds a warp but an added source does.</summary>
    public (WarpGroup Group, MixLane? MixLane) GroupOf(TrackRow row)
    {
        var stems = StemWarpReader.LanePaths(row).Select(reader.Read).ToList();
        MixLane? mixLane = null;

        if (
            stems.All(stem => !stem.IsWarped)
            && WarpEditor.MixLaneOf(AddedFiles(row), offsets) is { } lane
            && reader.MixLaneOf(lane) is { } mix
        )
        {
            mixLane = lane;
            stems.Insert(0, mix);
        }

        return (WarpGroup.Of(stems), mixLane);
    }

    /// <summary>Which stems a save would write, and the siblings it is drawn against; <paramref name="lender"/> is the group's lender.</summary>
    public (WarpSavePlan Plan, WarpSiblings Siblings) PlanFor(TrackRow row, StemWarp lender)
    {
        if (lender.IsMixLane)
            return (editor.PlanFromAdded(AddedFiles(row)), WarpSiblings.Of([]));

        var guides = Directory.Exists(paths.KeptWarpGuides)
            ? Directory.EnumerateFiles(paths.KeptWarpGuides)
            : [];
        var siblings = WarpSiblings.Of(
            row.Samples.Select(sample => sample.Path)
                .Where(sample => sample is { Length: > 0 })
                .Concat(guides)
                .Concat(row.WarpGuidePath is { Length: > 0 } guide ? [guide] : [])
                .Where(file => !file.EndsWith(".asd", StringComparison.OrdinalIgnoreCase))
        );

        return (
            WarpSiblings.Read(lender.Path) is { } song
                ? editor.Plan(siblings, song, AddedFiles(row))
                : new WarpSavePlan.Failed("its tags do not say which upload it was cut from"),
            siblings
        );
    }
}
