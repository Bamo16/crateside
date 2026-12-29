using Crateside.Core.Ableton;
using Crateside.Core.Plans;
using Crateside.Core.Samples;

namespace Crateside.Core.Tracks;

/// <summary>One vocal stem of a track as the Tags group lists it: the identity its answer is kept under and what the line calls it (#193).</summary>
/// <param name="Stem">The ledger's stem identity: the upload it was cut from and the preset, as the backing pass reads it from the file.</param>
/// <param name="Name">The preset without <c>Vocal - </c>, or <c>Acappella</c>.</param>
/// <param name="Title">The stem's full name, for the line's title.</param>
public sealed record VocalStem(string Stem, string Name, string Title)
{
    private const string Prefix = "Vocal - ";
    private const string Vocal = nameof(SampleType.Vocal);

    /// <summary>
    /// A track's vocal stems in plan order, uploaded acappellas last, then any other sample Live types
    /// as vocal. A separated vocal is a stem cut with a <c>Vocal - …</c> preset and an acappella an added
    /// source typed as vocal, unless Live's <c>Type</c> on the file says otherwise (ADR 0131).
    /// </summary>
    public static IReadOnlyList<VocalStem> Of(TrackRow row)
    {
        var presets = row
            .Plan.Presets.Select((preset, index) => (preset, index))
            .ToDictionary(
                pair => pair.preset,
                pair => pair.index,
                StringComparer.OrdinalIgnoreCase
            );

        var separated = row
            .Samples.Where(sample =>
                sample.Kind is StemKind.Preset
                && sample.Label.StartsWith(Prefix, StringComparison.Ordinal)
                && IsVocal(sample.LiveType, Vocal)
            )
            .OrderBy(sample =>
                sample.PresetId is { } id && presets.TryGetValue(id, out var index)
                    ? index
                    : int.MaxValue
            )
            .ThenBy(sample => sample.Label, StringComparer.Ordinal)
            .Select(sample => new VocalStem(
                $"{sample.SourceTrackKey ?? row.TrackKey}|{sample.Label}",
                sample.Label[Prefix.Length..],
                sample.Label
            ))
            .ToList();

        var acappellas = row
            .Plan.AddedSources.Where(source =>
                source.Type is SampleType.Vocal
                && IsVocal(
                    row.Samples.FirstOrDefault(sample =>
                        sample.SourceTrackKey == source.TrackKey
                    )?.LiveType,
                    Vocal
                )
            )
            .Select(
                (source, index) =>
                    new VocalStem(
                        $"{source.TrackKey}|{source.Label}",
                        index is 0 ? "Acappella" : $"Acappella {index + 1}",
                        source.Label
                    )
            )
            .ToList();

        var listed = separated.Concat(acappellas).Select(stem => stem.Stem).ToHashSet();
        var retyped = row
            .Samples.Where(sample => sample.LiveType is Vocal)
            .Select(sample => new VocalStem(
                $"{sample.SourceTrackKey ?? row.TrackKey}|{sample.Label}",
                sample.Label,
                sample.Label
            ))
            .Where(stem => !listed.Contains(stem.Stem))
            .DistinctBy(stem => stem.Stem);

        return [.. separated, .. acappellas, .. retyped];
    }

    private static bool IsVocal(string? live, string madeAs) => LiveType.Or(live, madeAs) is Vocal;
}
