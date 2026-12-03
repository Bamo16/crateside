using Crateside.Core.MusicBrainz;
using Crateside.Core.Samples;
using Crateside.Core.Tracks;

namespace Crateside;

/// <summary>
/// Asks MusicBrainz for the release year, label and cover of every track not asked yet, one at a
/// time. Never paused: it contends for nothing, and it writes nothing into the audio (ADR 0118).
/// </summary>
public sealed class ReleaseFillWorker(
    TracksService tracks,
    ReleaseFillStore store,
    ReleaseLookup lookup,
    TimeProvider time,
    ILogger<ReleaseFillWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan AfterNoAnswer = TimeSpan.FromMinutes(5);

    private readonly NewWork _newWork = new(
        tracks,
        rows =>
            rows.Where(row => row.ArtistAndTitle is not null && !IsSettled(store, row.TrackKey))
                .Select(row => row.TrackKey)
    );

    public override void Dispose()
    {
        _newWork.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;

            try
            {
                delay = await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Filling releases from MusicBrainz failed; trying again later"
                );

                delay = AfterNoAnswer;
            }

            await _newWork.WaitAsync(delay, stoppingToken);
        }
    }

    private async Task<TimeSpan> TickAsync(CancellationToken ct)
    {
        await tracks.EnsureFreshAsync(IdleDelay, ct);

        var owed = (tracks.Current?.Rows ?? [])
            .Where(row => row.ArtistAndTitle is not null && !IsSettled(store, row.TrackKey))
            .DistinctBy(row => row.TrackKey, StringComparer.Ordinal)
            .ToArray();
        var filled = 0;

        foreach (var row in owed)
        {
            if (
                row is not { ArtistAndTitle: (var artist, var title) }
                || DurationOf(row) is not { } duration
            )
                continue;

            var fill = store.Record(
                await lookup.AskAsync(row.TrackKey, artist, title, duration, time.GetUtcNow(), ct)
            );

            logger.LogInformation(
                "MusicBrainz on {TrackKey} ({Artist} - {Title}): {Outcome}",
                row.TrackKey,
                artist,
                title,
                fill.Outcome
            );

            if (fill.Outcome is ReleaseFillOutcome.NoAnswer)
                return AfterNoAnswer;

            filled++;
        }

        if (filled > 0)
            await tracks.RefreshAsync(ct);

        return IdleDelay;
    }

    private static bool IsSettled(ReleaseFillStore store, string trackKey) =>
        store.Of(trackKey) is { IsSettled: true };

    /// <summary>The track's length from the first of its audio files that can be read; stems are full length.</summary>
    private static TimeSpan? DurationOf(TrackRow row) =>
        row
            .Samples.Where(sample => File.Exists(sample.Path))
            .Select(sample => StemTagReader.Read(sample.Path)?.Duration)
            .FirstOrDefault(duration => duration is not null);
}
