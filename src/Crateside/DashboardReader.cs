using System.Diagnostics;
using Crateside.Components.Dashboard;
using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Library;
using Crateside.Core.Loudness;

namespace Crateside;

/// <summary>The dashboard's counts that take a read of the library and the ledger to work out.</summary>
public sealed record DashboardReading(
    KeyDistribution Distribution,
    IReadOnlyList<GenreGap> Gaps,
    TempoCounts Tempo,
    ArtistCounts Artists,
    AutoWarpCounts AutoWarps,
    IReadOnlyList<DriftCount> Drift,
    KeyDetectorCounts KeysBoth,
    KeyDetectorCounts KeysHigh,
    IReadOnlyList<(string? Value, int Songs)> Familiarity,
    LoudnessSpread Loudness
);

public interface IDashboardReader
{
    /// <summary>The counts as last worked out, or null before the first time.</summary>
    DashboardReading? Last { get; }

    /// <summary>Works the counts out again in the background; <paramref name="reread"/> reads the library again first.</summary>
    Task<DashboardReading> ReadAsync(bool reread = false);
}

/// <summary>Holds the last counts, so the page opens on them and replaces them when the new ones land.</summary>
public sealed class DashboardReader(
    LibrarySummary summary,
    GenreStore genres,
    FamiliarityStore familiarity,
    LedgerStore ledger,
    Leveling leveling,
    ILogger<DashboardReader> logger
) : IDashboardReader
{
    private readonly Lock _gate = new();
    private Task<DashboardReading>? _reading;

    public DashboardReading? Last { get; private set; }

    public Task<DashboardReading> ReadAsync(bool reread = false)
    {
        lock (_gate)
        {
            if (!reread && _reading is { IsCompleted: false } running)
                return running;

            var before = _reading;

            return _reading = Task.Run(async () =>
            {
                // One read at a time, so an older one cannot land over a newer one.
                if (before is not null)
                    await ((Task)before).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

                return Last = Read(reread);
            });
        }
    }

    private DashboardReading Read(bool reread)
    {
        var started = Stopwatch.GetTimestamp();
        var distribution = reread ? summary.Refresh() : summary.Current;
        var songs = distribution.Songs;
        var evidence = ledger.LatestEvidence().Values;
        var keys = ledger.Read();
        var records = familiarity.Read();
        var written = songs.Select(song => records.GetValueOrDefault(song.Song)?.Written).ToList();
        var counted = Stopwatch.GetElapsedTime(started);
        var loudness = leveling.Spread();
        var took = Stopwatch.GetElapsedTime(started);

        if (took is { TotalSeconds: >= 0.5 })
            logger.LogInformation(
                "Reading the dashboard took {Elapsed} ms, {Loudness} ms of it the loudness spread",
                (long)took.TotalMilliseconds,
                (long)(took - counted).TotalMilliseconds
            );

        return new(
            distribution,
            GenreGaps.From(genres.Read().Values),
            TempoCounts.From(songs),
            ArtistCounts.From(songs),
            AutoWarpCounts.From(songs.ToList()),
            DriftCount.From(songs),
            KeyDetectorCounts.From(evidence, keys, highOnly: false),
            KeyDetectorCounts.From(evidence, keys, highOnly: true),
            [
                .. FamiliarityVocabulary.All.Select(value =>
                    ((string?)value, written.Count(w => w == value))
                ),
                (null, written.Count(w => w is null)),
            ],
            loudness
        );
    }
}
