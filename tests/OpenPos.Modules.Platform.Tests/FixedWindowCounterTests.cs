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

    [Fact]
    public void Hit_UpToTheLimit_AllowsAndCountsDownTheRemainingRequests()
    {
        var counter = new FixedWindowCounter(new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 20, TimeSpan.Zero)));

        var first = counter.Hit("key:a", 3);
        var second = counter.Hit("key:a", 3);
        var third = counter.Hit("key:a", 3);

        Assert.All(new[] { first, second, third }, decision => Assert.True(decision.Allowed));
        Assert.Equal([2, 1, 0], new[] { first.Remaining, second.Remaining, third.Remaining });
        Assert.All(new[] { first, second, third }, decision => Assert.Equal(3, decision.Limit));
        Assert.Equal(40, first.ResetSeconds);
    }

    [Fact]
    public void Hit_BeyondTheLimit_RejectsUntilTheWindowResets()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 50, TimeSpan.Zero));
        var counter = new FixedWindowCounter(time);
        counter.Hit("ip:1.1.1.1", 1);

        var rejected = counter.Hit("ip:1.1.1.1", 1);
        time.Advance(TimeSpan.FromSeconds(11));
        var afterReset = counter.Hit("ip:1.1.1.1", 1);

        Assert.False(rejected.Allowed);
        Assert.Equal(0, rejected.Remaining);
        Assert.Equal(10, rejected.ResetSeconds);
        Assert.True(afterReset.Allowed);
    }

    [Fact]
    public void Hit_WithDifferentPartitions_CountsThemSeparately()
    {
        var counter = new FixedWindowCounter(new ManualTime(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero)));
        counter.Hit("key:a", 1);

        Assert.False(counter.Hit("key:a", 1).Allowed);
        Assert.True(counter.Hit("key:b", 1).Allowed);
    }
}
