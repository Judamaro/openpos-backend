// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class FixedWindowCounterTests
{
    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FailingStore : IRateLimitStore
    {
        public Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, int limit, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("down");
    }

    private static FixedWindowCounter CounterAt(TimeProvider time) =>
        new(new MemoryRateLimitStore(), time, NullLogger<FixedWindowCounter>.Instance);

    [Fact]
    public async Task Hit_UpToTheLimit_AllowsAndCountsDownTheRemainingRequests()
    {
        var counter = CounterAt(new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 20, TimeSpan.Zero)));

        var first = await counter.HitAsync("key:a", 3);
        var second = await counter.HitAsync("key:a", 3);
        var third = await counter.HitAsync("key:a", 3);

        Assert.All(new[] { first, second, third }, decision => Assert.True(decision.Allowed));
        Assert.Equal([2, 1, 0], new[] { first.Remaining, second.Remaining, third.Remaining });
        Assert.All(new[] { first, second, third }, decision => Assert.Equal(3, decision.Limit));
        Assert.Equal(40, first.ResetSeconds);
    }

    [Fact]
    public async Task Hit_BeyondTheLimit_RejectsUntilTheWindowResets()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 50, TimeSpan.Zero));
        var counter = CounterAt(time);
        await counter.HitAsync("ip:1.1.1.1", 1);

        var rejected = await counter.HitAsync("ip:1.1.1.1", 1);
        time.Advance(TimeSpan.FromSeconds(11));
        var afterReset = await counter.HitAsync("ip:1.1.1.1", 1);

        Assert.False(rejected.Allowed);
        Assert.Equal(0, rejected.Remaining);
        Assert.Equal(10, rejected.ResetSeconds);
        Assert.True(afterReset.Allowed);
    }

    [Fact]
    public async Task Hit_WithDifferentPartitions_CountsThemSeparately()
    {
        var counter = CounterAt(new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero)));
        await counter.HitAsync("key:a", 1);

        Assert.False((await counter.HitAsync("key:a", 1)).Allowed);
        Assert.True((await counter.HitAsync("key:b", 1)).Allowed);
    }

    [Fact]
    public async Task Increment_BeyondTheLimit_StopsCountingAtLimitPlusOne()
    {
        var store = new MemoryRateLimitStore();
        var windowStart = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        var counts = new List<int>();

        for (var call = 0; call < 5; call++)
        {
            counts.Add(await store.IncrementAsync("key:a", windowStart, 2));
        }

        Assert.Equal([1, 2, 3, 3, 3], counts.ToArray());
    }

    [Fact]
    public async Task Increment_ForAnOlderWindow_DoesNotTouchTheCurrentWindow()
    {
        var store = new MemoryRateLimitStore();
        var current = new DateTimeOffset(2026, 11, 28, 10, 1, 0, TimeSpan.Zero);
        await store.IncrementAsync("key:a", current, 5);
        await store.IncrementAsync("key:a", current, 5);

        var delayed = await store.IncrementAsync("key:a", current.AddMinutes(-1), 5);
        var next = await store.IncrementAsync("key:a", current, 5);

        Assert.Equal(1, delayed);
        Assert.Equal(3, next);
    }

    [Fact]
    public async Task Hit_WhenTheStoreFails_AllowsTheRequest()
    {
        var counter = new FixedWindowCounter(new FailingStore(), new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 20, TimeSpan.Zero)), NullLogger<FixedWindowCounter>.Instance);

        var decision = await counter.HitAsync("key:a", 3);

        Assert.True(decision.Allowed);
        Assert.Equal(40, decision.ResetSeconds);
    }
}
