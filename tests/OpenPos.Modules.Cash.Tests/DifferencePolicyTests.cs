// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Tests;

public sealed class DifferencePolicyTests
{
    [Theory]
    [InlineData(-1000, 2000, false)]
    [InlineData(-2000, 2000, false)]
    [InlineData(-2001, 2000, true)]
    [InlineData(-15000, 2000, true)]
    [InlineData(0, 2000, false)]
    [InlineData(5000, 2000, true)]
    [InlineData(1, 0, true)]
    [InlineData(0, 0, false)]
    public void Out_of_tolerance_is_strictly_beyond_the_tolerance_in_either_direction(int difference, int tolerance, bool outOfTolerance) =>
        Assert.Equal(outOfTolerance, CashDifferencePolicy.IsOutOfTolerance(difference, tolerance));

    [Fact]
    public void The_difference_is_counted_minus_expected() =>
        Assert.Equal(-1000m, CashDifferencePolicy.Difference(249000m, 250000m));
}
