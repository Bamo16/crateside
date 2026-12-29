using System.Globalization;
using Crateside.Core.Ledger;
using Crateside.Core.Samples;
using Microsoft.EntityFrameworkCore;

namespace Crateside.Core.MusicBrainz;

/// <summary>Keeps each track's <see cref="TrackYears"/> in the ledger, by the source its files name (ADR 0118).</summary>
public sealed class TrackYearStore(LedgerStore ledger)
{
    private readonly Lock _gate = new();

    private Dictionary<string, TrackYears>? _cached;

    public IReadOnlyDictionary<string, TrackYears> Read()
    {
        lock (_gate)
            return new Dictionary<string, TrackYears>(_cached ??= Load(), StringComparer.Ordinal);
    }

    /// <summary>Records the years of files a download or a separation has just written.</summary>
    public void Wrote(IEnumerable<string> paths) => Record(paths, written: true);

    /// <summary>
    /// Records the years already on the files under these folders, for each track that has no record
    /// yet. None of them can be shown to be the user's.
    /// </summary>
    public void Saw(IEnumerable<string> folders) =>
        Record(
            folders
                .Where(Directory.Exists)
                .SelectMany(folder =>
                    Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                )
                .Where(SampleFiles.IsAudio),
            written: false
        );

    private void Record(IEnumerable<string> paths, bool written)
    {
        var tracks = paths
            .Select(StemTagReader.Read)
            .OfType<StemTags>()
            .Where(tags => tags.SourceTrackKey is not null)
            .GroupBy(tags => tags.SourceTrackKey!, StringComparer.Ordinal)
            .ToList();

        lock (_gate)
        {
            var records = _cached ??= Load();

            foreach (var track in tracks)
            {
                var held = records.GetValueOrDefault(track.Key);

                if (held is not null && !written)
                    continue;

                var years = track.Select(tags => tags.Year).OfType<int>().ToHashSet();
                years.UnionWith(held?.Written ?? new HashSet<int>());

                if (held is not null && held.Written.SetEquals(years))
                    continue;

                var record = new TrackYears(years, held?.AtDownload ?? written);
                records[track.Key] = record;
                ledger.Save(context =>
                    context.Upsert(
                        context.TrackYears,
                        row => row.TrackKey == track.Key,
                        new TrackYearRow
                        {
                            TrackKey = track.Key,
                            Years = string.Join(',', record.Written.Order()),
                            AtDownload = record.AtDownload,
                        }
                    )
                );
            }
        }
    }

    private Dictionary<string, TrackYears> Load() =>
        ledger
            .Query(context => context.TrackYears.AsNoTracking().ToList())
            .ToDictionary(
                row => row.TrackKey,
                row => new TrackYears(
                    row.Years.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(year => int.Parse(year, CultureInfo.InvariantCulture))
                        .ToHashSet(),
                    row.AtDownload
                ),
                StringComparer.Ordinal
            );
}
