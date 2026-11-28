// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Tests;

public sealed class CashBreakdownTests
{
    private static CashBreakdown Of(params (decimal, int)[] lines) => CashBreakdown.Create(lines).Value;

    [Fact]
    public void The_total_is_the_sum_of_value_times_count() =>
        Assert.Equal(123000m, Of((50000m, 2), (20000m, 1), (1000m, 3)).Total);

    [Fact]
    public void Repeated_denominations_are_added_and_zero_counts_dropped()
    {
        var breakdown = Of((1000m, 2), (1000m, 3), (500m, 0));

        Assert.Single(breakdown.Counts);
        Assert.Equal(5, breakdown.Counts[1000m]);
    }

    [Fact]
    public void A_total_that_differs_from_the_sum_is_a_breakdown_mismatch()
    {
        var result = Of((50000m, 2)).VerifyTotal(90000m);

        Assert.True(result.IsFailure);
        Assert.Equal("BREAKDOWN_MISMATCH", result.Error.Code);
        Assert.True(Of((50000m, 2)).VerifyTotal(100000m).IsSuccess);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-50, 1)]
    [InlineData(1000, -1)]
    public void Invalid_lines_are_rejected(int value, int count) =>
        Assert.True(CashBreakdown.Create([(value, count)]).IsFailure);
}
