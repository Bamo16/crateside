using System.Net;
using System.Net.Http.Headers;
using Crateside.Core.MusicBrainz;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.MusicBrainz;

public sealed class MusicBrainzGateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_lookups_racing_are_spaced_one_point_one_seconds_apart()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        using var gate = new MusicBrainzGate(time);
        var started = time.GetUtcNow();
        var passed = new List<TimeSpan>();

        async Task AskAsync()
        {
            await gate.WaitAsync(Ct);

            lock (passed)
                passed.Add(time.GetUtcNow() - started);
        }

        var first = AskAsync();
        var second = AskAsync();

        await first;

        Assert.False(second.IsCompleted);

        time.Advance(TimeSpan.FromSeconds(1.0));
        await Task.Yield();

        Assert.False(second.IsCompleted);

        time.Advance(TimeSpan.FromSeconds(0.1));
        await second;

        Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(1.1)], passed);
    }

    [Fact]
    public async Task A_request_after_the_interval_has_passed_goes_straight_through()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        using var gate = new MusicBrainzGate(time);

        await gate.WaitAsync(Ct);
        time.Advance(TimeSpan.FromSeconds(5));

        await gate.WaitAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
    }

    /// <summary>Answers 503 the first <paramref name="busy"/> times, then 200; notes when each request came.</summary>
    private sealed class Busy(TimeProvider time, int busy, TimeSpan? retryAfter = null)
        : HttpMessageHandler
    {
        private int _busy = busy;

        public List<DateTimeOffset> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            lock (Asked)
                Asked.Add(time.GetUtcNow());

            if (_busy-- <= 0)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

            var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

            if (retryAfter is { } after)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(after);

            return Task.FromResult(response);
        }
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 10; i++)
            await Task.Delay(1, Ct);
    }

    [Fact]
    public async Task A_busy_reply_is_asked_again_after_a_doubling_backoff()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero));
        using var gate = new MusicBrainzGate(time);
        var busy = new Busy(time, busy: 2);
        var started = time.GetUtcNow();

        var asking = gate.GetAsync(new HttpClient(busy), "https://musicbrainz.org/ws/2/x", Ct);

        for (var second = 0; second < 10 && !asking.IsCompleted; second++)
        {
            await SettleAsync();
            time.Advance(TimeSpan.FromSeconds(1));
        }

        using var response = await asking;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6)],
            busy.Asked.Select(at => at - started)
        );
    }

    [Fact]
    public async Task A_busy_reply_holds_back_every_other_lookup_for_its_retry_after()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero));
        using var gate = new MusicBrainzGate(time);
        var busy = new Busy(time, busy: 1, retryAfter: TimeSpan.FromSeconds(10));

        var asking = gate.GetAsync(new HttpClient(busy), "https://musicbrainz.org/ws/2/x", Ct);
        await SettleAsync();
        var other = gate.WaitAsync(Ct);

        time.Advance(TimeSpan.FromSeconds(9.9));
        await SettleAsync();

        Assert.False(asking.IsCompleted);
        Assert.False(other.IsCompleted);

        time.Advance(TimeSpan.FromSeconds(0.1));
        await SettleAsync();
        time.Advance(TimeSpan.FromSeconds(1.1));
        await SettleAsync();

        using var response = await asking;
        await other;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_reply_busy_through_every_attempt_is_returned_as_it_came()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero));
        using var gate = new MusicBrainzGate(time, TimeSpan.Zero, TimeSpan.Zero);
        var busy = new Busy(time, busy: int.MaxValue);

        using var response = await gate.GetAsync(
            new HttpClient(busy),
            "https://musicbrainz.org/ws/2/x",
            Ct
        );

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(MusicBrainzGate.Attempts, busy.Asked.Count);
    }
}
