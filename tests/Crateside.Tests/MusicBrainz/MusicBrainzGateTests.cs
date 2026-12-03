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
}
