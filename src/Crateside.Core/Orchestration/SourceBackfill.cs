using System.Text.Json.Serialization;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration;

/// <summary>
/// Downloads the source of every library track that has none held or kept, through the path
/// crateside downloads with, for the retention to keep (#133). Network and CPU only.
/// </summary>
public sealed class SourceBackfill(
    LedgerStore store,
    WorkingSet workingSet,
    DownloadRunner downloads,
    TimeProvider time,
    CratesidePaths paths
)
{
    /// <summary>GUESSED from 68 downloads at 3.0 GB (#133), not measured on the library.</summary>
    public const long GuessedBytesPerSource = 45_000_000;

    /// <summary>Video IDs of library tracks, judged by the ledger or not, with no source held or kept.</summary>
    public IReadOnlyList<string> Missing()
    {
        var processed = ProcessedTracks.Scan(
            store.Read(),
            [paths.StagingFolder, paths.LibraryFolder]
        );
        var held = workingSet
            .TrackKeys.Where(trackKey => workingSet.TryGetSource(trackKey, out _))
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. processed
                .StemsByTrackKey.Keys.Where(trackKey =>
                    TrackKeys.IsVideoId(trackKey)
                    && !held.Contains(trackKey)
                    && processed
                        .StemsFor(trackKey)
                        .Any(stem =>
                            stem.Root.Equals(
                                paths.LibraryFolder,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                    && !processed.StemsFor(trackKey).Any(stem => stem.IsVerbatimSource)
                )
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Downloads each in turn, stopping when canceled; <paramref name="onEach"/> hears every result.</summary>
    public async Task<IReadOnlyList<BackfillResult>> RunAsync(
        IReadOnlyList<string> trackKeys,
        Action<BackfillResult>? onEach = null,
        CancellationToken ct = default
    )
    {
        List<BackfillResult> results = [];

        foreach (var trackKey in trackKeys)
        {
            if (ct.IsCancellationRequested)
                break;

            if (!TrackKeys.IsVideoId(trackKey))
                continue;

            var putBack = workingSet.Snapshot(trackKey);

            // First, so the janitor reads the folder as joined to the store and not as a judging run's.
            workingSet.Prepare(trackKey);
            workingSet.RecordLeftStaging(trackKey, time.GetUtcNow(), adHoc: true);

            var download = await downloads.RunAsync(
                $"https://www.youtube.com/watch?v={trackKey}",
                workingSet.Prepare(trackKey),
                ct: ct
            );

            if (download is { IsSuccess: true, Acquisition: { } acquisition })
                workingSet.SaveAcquisition(trackKey, acquisition);
            else
                putBack();

            var result = new BackfillResult(
                trackKey,
                download.NoPremium is not null ? "this upload has no Premium audio"
                    : download.PausedFor is not null ? "YouTube downloads are paused"
                    : download.Error
            )
            {
                NoPremium = download.NoPremium is not null,
                Paused = download.PausedFor is not null,
            };

            results.Add(result);
            onEach?.Invoke(result);

            // The rest would only be refused the same way.
            if (result.Paused)
                break;
        }

        return results;
    }
}

/// <param name="Error">Null when the source was downloaded.</param>
public sealed record BackfillResult(
    [property: JsonPropertyName("videoId")] string TrackKey,
    string? Error
)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NoPremium { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Paused { get; init; }
}

/// <summary>What is said of the downloads a backfill could not make, under its count.</summary>
public static class BackfillWords
{
    /// <param name="filled">How many were downloaded.</param>
    /// <param name="total">How many were asked for.</param>
    public static IReadOnlyList<string> Problems(
        IReadOnlyList<BackfillResult> failures,
        int filled,
        int total,
        Func<string, string> nameOf
    )
    {
        List<string> said = [];
        var refused = failures.Where(failure => failure.NoPremium).ToList();

        if (refused.Count > 0)
            said.Add(
                $"No Premium on the upload, {refused.Count}: {string.Join(", ", refused.Select(failure => nameOf(failure.TrackKey)))}"
            );

        if (failures.Any(failure => failure.Paused))
        {
            // The one the pause was found on was tried and is not counted among those before it.
            var tried = filled + failures.Count;
            said.Add(
                $"Stopped after {tried - 1}: YouTube downloads are paused. The other {total - tried + 1} were not tried."
            );
        }

        said.AddRange(
            failures
                .Where(failure => failure is { NoPremium: false, Paused: false })
                .Select(failure => $"{nameOf(failure.TrackKey)}: {failure.Error}")
        );

        return said;
    }
}
