namespace Crateside.Core.MusicBrainz;

/// <summary>Spaces every MusicBrainz request from the app, whichever lookup makes it, which MusicBrainz allows one a second of (ADR 0118).</summary>
public sealed class MusicBrainzGate : IDisposable
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1.1);

    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public MusicBrainzGate(TimeProvider time)
        : this(time, DefaultInterval) { }

    internal MusicBrainzGate(TimeProvider time, TimeSpan interval)
    {
        _time = time;
        _interval = interval;
    }

    /// <summary>Returns when a request may be made; the next caller waits one interval after it.</summary>
    public async Task WaitAsync(CancellationToken ct)
    {
        await _turn.WaitAsync(ct);

        try
        {
            if (_next - _time.GetUtcNow() is { Ticks: > 0 } wait)
                await Task.Delay(wait, _time, ct);

            _next = _time.GetUtcNow() + _interval;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();
}
