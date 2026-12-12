using System.Net;

namespace Crateside.Core.MusicBrainz;

/// <summary>
/// Spaces every MusicBrainz request from the app, whichever lookup makes it, which MusicBrainz allows one a
/// second of (ADR 0118), and rides out its "server is busy" replies: a 503 holds every caller back and the
/// same request is asked again, so one busy moment does not cost a lookup its answer.
/// </summary>
public sealed class MusicBrainzGate : IDisposable
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1.1);

    private static readonly TimeSpan DefaultBusyBackoff = TimeSpan.FromSeconds(2);

    /// <summary>The longest one backoff lasts, whatever Retry-After asks; longer is the caller's later retry.</summary>
    private static readonly TimeSpan LongestBackoff = TimeSpan.FromMinutes(1);

    /// <summary>One request and its retries: 2, 4, 8, 16 and 32 s of backoff, about a minute in all.</summary>
    internal const int Attempts = 6;

    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _busyBackoff;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public MusicBrainzGate(TimeProvider time)
        : this(time, DefaultInterval, DefaultBusyBackoff) { }

    internal MusicBrainzGate(TimeProvider time, TimeSpan interval)
        : this(time, interval, DefaultBusyBackoff) { }

    internal MusicBrainzGate(TimeProvider time, TimeSpan interval, TimeSpan busyBackoff)
    {
        _time = time;
        _interval = interval;
        _busyBackoff = busyBackoff;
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

    /// <summary>
    /// GETs <paramref name="url"/> in its turn. A 503 (MusicBrainz busy, or over its rate) holds every caller
    /// back for the Retry-After or a doubling backoff, whichever is longer, then asks again; once
    /// <see cref="Attempts"/> are spent the last reply is returned as it came.
    /// </summary>
    public async Task<HttpResponseMessage> GetAsync(
        HttpClient client,
        string url,
        CancellationToken ct
    )
    {
        for (var attempt = 1; ; attempt++)
        {
            await WaitAsync(ct);

            var response = await client.GetAsync(url, ct);

            if (response.StatusCode is not HttpStatusCode.ServiceUnavailable || attempt == Attempts)
                return response;

            var backoff = Backoff(response, attempt);

            response.Dispose();
            await HoldBackAsync(backoff, ct);
        }
    }

    private TimeSpan Backoff(HttpResponseMessage response, int attempt)
    {
        var asked = response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - _time.GetUtcNow(),
            _ => TimeSpan.Zero,
        };
        var doubling = _busyBackoff * Math.Pow(2, attempt - 1);

        return TimeSpan.FromTicks(
            Math.Min(Math.Max(asked.Ticks, doubling.Ticks), LongestBackoff.Ticks)
        );
    }

    /// <summary>No caller's next request goes before <paramref name="backoff"/> has passed.</summary>
    private async Task HoldBackAsync(TimeSpan backoff, CancellationToken ct)
    {
        await _turn.WaitAsync(ct);

        try
        {
            var until = _time.GetUtcNow() + backoff;

            if (until > _next)
                _next = until;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();
}
