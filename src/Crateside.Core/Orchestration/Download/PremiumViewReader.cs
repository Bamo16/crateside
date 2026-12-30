using Crateside.Core.Playlist;
using Crateside.Core.WorkLists;

namespace Crateside.Core.Orchestration.Download;

/// <summary>The setting and the pause, as the pages and the API show them.</summary>
public sealed record PremiumView
{
    public required PremiumAudio Audio { get; init; }

    public required bool DownloadsPaused { get; init; }

    /// <summary>What the last check or refusal found; null when not paused.</summary>
    public SessionOutcome? Reason { get; init; }

    public DateTimeOffset? PausedSince { get; init; }

    public DateTimeOffset? LastCheckedAt { get; init; }

    /// <summary>A later check that got no answer; null once one does.</summary>
    public DateTimeOffset? UnansweredAt { get; init; }

    /// <summary>YouTube downloads the pause holds up; null when the playlist cannot be read.</summary>
    public int? WaitingDownloads { get; init; }
}

public interface IPremiumViewReader
{
    Task<PremiumView> ReadAsync(CancellationToken ct = default);

    /// <summary><em>Check now</em>: asks the session while paused, and answers with what is then so.</summary>
    Task<PremiumView> CheckAsync(CancellationToken ct = default);

    Task<PremiumView> ChooseAsync(PremiumAudio audio, CancellationToken ct = default);
}

public sealed class PremiumViewReader(
    PremiumSession premium,
    DownloadSelector selector,
    WorkListService workLists,
    PremiumUpgrade? upgrades = null
) : IPremiumViewReader
{
    public async Task<PremiumView> ReadAsync(CancellationToken ct = default)
    {
        int? waiting = 0;

        if (premium.Pause is not null)
        {
            try
            {
                waiting =
                    selector.Waiting(await workLists.ReadAsync(ct)).Count
                    + (upgrades?.AwaitingDownload ?? 0);
            }
            catch (PlaylistUnavailableException)
            {
                waiting = null;
            }
        }

        var pause = premium.Pause;

        return new PremiumView
        {
            Audio = premium.Audio,
            DownloadsPaused = pause is not null,
            Reason = pause?.Reason,
            PausedSince = pause?.Since,
            LastCheckedAt = pause?.CheckedAt,
            UnansweredAt = pause?.UnansweredAt,
            WaitingDownloads = pause is null ? 0 : waiting,
        };
    }

    public async Task<PremiumView> CheckAsync(CancellationToken ct = default)
    {
        await premium.CheckAsync(ct);

        return await ReadAsync(ct);
    }

    public Task<PremiumView> ChooseAsync(PremiumAudio audio, CancellationToken ct = default)
    {
        premium.Choose(audio);

        // With nothing left to ask for, a run ends as Stop ends it.
        if (audio is PremiumAudio.NonPremium)
            upgrades?.Stop();

        return ReadAsync(ct);
    }
}
