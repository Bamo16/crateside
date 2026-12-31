using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Playlist;

namespace Crateside.Core.Tracks;

/// <summary>Produces a fresh <see cref="TracksView"/>. The expensive part, behind a name.</summary>
public interface ITracksReader
{
    Task<TracksView> ReadAsync(CancellationToken ct = default);
}

/// <summary>Holds the composed rows, and decides when they are worth rebuilding.</summary>
public sealed class TracksService : IDisposable
{
    /// <summary>How long to wait for the announcements to stop before rebuilding.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);

    /// <summary>How often the poll wakes to ask whether the rows have gone stale.</summary>
    private static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(1);

    /// <summary>Tracks already announced as ready to warp, so each is announced once.</summary>
    private readonly HashSet<string> _announced = [with(StringComparer.Ordinal)];

    private readonly Lock _gate = new();
    private readonly ITracksReader _reader;
    private readonly PlaylistSettingsStore? _settings;
    private readonly StageHub _hub;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly ITimer _poll;

    /// <summary>Whether a read has landed yet, which is what makes the first one different.</summary>
    private bool _seeded;

    private TaskCompletionSource? _running;
    private TaskCompletionSource? _next;
    private DateTimeOffset _runningSince;

    private readonly ActionLog? _actions;
    private DateTimeOffset _filedSince;

    /// <param name="settings">How stale the rows may get with nothing announced; without it the poll is off.</param>
    public TracksService(
        ITracksReader reader,
        StageHub hub,
        TimeProvider? time = null,
        PlaylistSettingsStore? settings = null,
        ActionLog? actions = null
    )
    {
        _reader = reader;
        _actions = actions;
        _settings = settings;
        _hub = hub;
        _time = time ?? TimeProvider.System;
        _filedSince = _time.GetUtcNow();

        _timer = _time.CreateTimer(
            _ => _ = RefreshAsync(),
            null,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan
        );

        _poll = _time.CreateTimer(_ => _ = PollAsync(), null, Heartbeat, Heartbeat);

        _hub.Changed += OnStageChanged;
    }

    /// <summary>Raised once a rebuild has landed, on whatever thread finished it.</summary>
    public event Action? Changed;

    /// <summary>Raised the first time a track is seen to be ready to warp, once per track.</summary>
    public event Action<TrackRow>? ReadyToWarp;

    /// <summary>Raised once for each track taken from the playlist whose song was already filed (#84).</summary>
    public event Action<UserAction>? AlreadyFiled;

    /// <summary>The rows as last built, or null before the first read.</summary>
    public TracksView? Current { get; private set; }

    /// <summary>The keys that are tracks of their own, as the rows were last built; none before the first read.</summary>
    public IReadOnlySet<string> Keys =>
        (Current?.Rows ?? []).Select(row => row.TrackKey).ToHashSet(StringComparer.Ordinal);

    /// <summary>When the rows were last rebuilt, whether or not that rebuild succeeded.</summary>
    public DateTimeOffset? LastReadAt { get; private set; }

    /// <summary>Rebuilds if the rows are older than <paramref name="maxAge"/>, joining a read already in flight that began within it.</summary>
    public Task EnsureFreshAsync(TimeSpan maxAge, CancellationToken ct = default)
    {
        if (Current is not null && LastReadAt is { } read && _time.GetUtcNow() - read < maxAge)
            return Task.CompletedTask;

        lock (_gate)
            if (_running is { } running && _time.GetUtcNow() - _runningSince < maxAge)
                return Settled(running.Task, ct);

        return RefreshAsync(ct);
    }

    /// <summary>Why the last rebuild failed, or null if it did not.</summary>
    public string? LastError { get; private set; }

    public void Dispose()
    {
        _hub.Changed -= OnStageChanged;
        _timer.Dispose();
        _poll.Dispose();
    }

    /// <summary>
    /// Rebuilds now, whatever the timer was going to do. A call that arrives mid-read waits for one
    /// follow-up read, which all such callers share, since the read in flight may predate their change.
    /// </summary>
    public Task RefreshAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_running is null)
            {
                _running = NewRead();
                _runningSince = _time.GetUtcNow();
                _ = Task.Run(ReadUntilIdleAsync, CancellationToken.None);

                return Settled(_running.Task, ct);
            }

            return Settled((_next ??= NewRead()).Task, ct);
        }
    }

    private static TaskCompletionSource NewRead() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A caller giving up stops waiting; the shared read carries on for the others.</summary>
    private static async Task Settled(Task read, CancellationToken ct)
    {
        try
        {
            await read.WaitAsync(ct);
        }
        catch (OperationCanceledException) { }
    }

    private async Task ReadUntilIdleAsync()
    {
        while (true)
        {
            try
            {
                await ReadOnceAsync();
            }
            catch (Exception ex)
            {
                // A handler of Changed threw; the waiters must still be released.
                LastError = ex.Message;
            }

            TaskCompletionSource done;
            bool again;

            lock (_gate)
            {
                done = _running!;
                again = _next is not null;
                _running = _next;
                _next = null;
                _runningSince = _time.GetUtcNow();
            }

            done.SetResult();

            if (!again)
                return;
        }
    }

    private async Task ReadOnceAsync()
    {
        try
        {
            Current = await _reader.ReadAsync();
            LastError = null;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }

        // Stamped on failure too.
        LastReadAt = _time.GetUtcNow();

        if (Current is { } current)
            Announce(current);

        AnnounceFiled();

        Changed?.Invoke();
    }

    /// <summary>Says which tracks have newly become the user's turn, and remembers saying it.</summary>
    private void Announce(TracksView view)
    {
        List<TrackRow> fresh;

        lock (_announced)
        {
            var ready = view.Rows.Where(row => row.State is TrackState.ReadyToWarp).ToList();

            if (!_seeded)
            {
                _seeded = true;

                foreach (var row in ready)
                    _announced.Add(row.TrackKey);

                return;
            }

            // A track leaving ready-to-warp and returning counts as arriving again — e.g. after a
            // re-cut.
            _announced.IntersectWith(ready.Select(row => row.TrackKey));

            fresh = [.. ready.Where(row => _announced.Add(row.TrackKey))];
        }

        foreach (var row in fresh)
            ReadyToWarp?.Invoke(row);
    }

    private void AnnounceFiled()
    {
        if (_actions is null)
            return;

        List<UserAction> filed;

        lock (_announced)
        {
            filed =
            [
                .. _actions
                    .All()
                    .Where(action =>
                        action is { Kind: UserActionKind.ArrivedAlreadyFiled }
                        && action.At > _filedSince
                    ),
            ];

            if (filed is [.., { At: var lastFiled }])
                _filedSince = lastFiled;
        }

        foreach (var action in filed)
            AlreadyFiled?.Invoke(action);
    }

    private Task PollAsync() =>
        _settings?.Read().RefreshInterval is { Ticks: > 0 } freshness
            ? EnsureFreshAsync(freshness)
            : Task.CompletedTask;

    /// <summary>Restarts the quiet period, so a burst of announcements costs one rebuild.</summary>
    private void OnStageChanged(StageChange change) =>
        _timer.Change(Quiet, Timeout.InfiniteTimeSpan);
}
