// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

public sealed class CustomerStatsTests
{
    [Theory]
    [InlineData(2, 20000, 10000)]
    [InlineData(3, 10000, 3333.3333)]
    [InlineData(0, 0, 0)]
    [InlineData(-1, -10000, 0)]
    public void AverageTicket_ByPurchases_DividesTheTotalSpent(int purchases, double total, double expected)
    {
        Assert.Equal((decimal)expected, CustomerStats.AverageTicket(purchases, (decimal)total));
    }
}
