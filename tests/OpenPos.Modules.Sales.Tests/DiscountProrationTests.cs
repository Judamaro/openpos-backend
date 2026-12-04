// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>The pure proration of POS-05: proportional shares rounded to the minor unit, the residue on the largest weight, sums always exact.</summary>
public sealed class DiscountProrationTests
{
    [Theory]
    [InlineData(0, 1000, "1,1,1", "334,333,333")]
    [InlineData(0, 100, "2,1", "67,33")]
    [InlineData(2, 10.00, "1,1,1", "3.34,3.33,3.33")]
    [InlineData(2, 0.05, "1,1,1", "0.01,0.02,0.02")]
    [InlineData(3, 1.000, "1,1,1", "0.334,0.333,0.333")]
    [InlineData(3, 0.002, "1,1,1", "0.000,0.001,0.001")]
    [InlineData(0, 3, "1,1,1,1,1,1", "0,0,0,1,1,1")]
    public void Prorate_WithRoundingResidue_AdjustsTheLargestWeightsAndAddsUp(int minor, double total, string weights, string expected)
    {
        var shares = DiscountProration.Prorate((decimal)total, Parse(weights), minor, RoundingMode.HalfUp);

        Assert.Equal(Parse(expected), shares);
        Assert.Equal((decimal)total, shares.Sum());
    }

    [Fact]
    public void Prorate_WithLargestWeightNotFirst_GivesResidueToTheLargest()
    {
        var shares = DiscountProration.Prorate(101m, [1m, 3m, 3m], 0, RoundingMode.HalfUp);

        Assert.Equal(new[] { 14m, 44m, 43m }, shares);
        Assert.Equal(101m, shares.Sum());
    }

    [Fact]
    public void Prorate_WithRoundingUp_TakesTheNegativeResidueFromTheLargest()
    {
        var shares = DiscountProration.Prorate(3m, [1m, 1m, 1m, 1m, 1m, 1m], 0, RoundingMode.HalfUp);

        Assert.Equal(3m, shares.Sum());
        Assert.All(shares, share => Assert.True(share >= 0));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    public void Prorate_WithManyAmounts_AlwaysAddsUpToTheTotal(int minor, int seed)
    {
        var random = new Random(seed);
        var scale = (decimal)Math.Pow(10, minor);
        for (var round = 0; round < 500; round++)
        {
            var total = random.Next(1, 100_000) / scale;
            var weights = Enumerable.Range(0, random.Next(2, 11)).Select(_ => (decimal)random.Next(1, 5000) / 10m).ToList();

            var shares = DiscountProration.Prorate(total, weights, minor, RoundingMode.HalfUp);

            Assert.Equal(total, shares.Sum());
            Assert.All(shares, share => Assert.True(share >= 0));
        }
    }

    [Fact]
    public void Prorate_WithZeroWeightsOrTotal_ReturnsZeros()
    {
        Assert.Equal(new[] { 0m, 0m }, DiscountProration.Prorate(10m, [0m, 0m], 0, RoundingMode.HalfUp));
        Assert.Equal(new[] { 0m, 0m }, DiscountProration.Prorate(0m, [1m, 1m], 0, RoundingMode.HalfUp));
    }

    private static decimal[] Parse(string values) =>
        [.. values.Split(',').Select(value => decimal.Parse(value, CultureInfo.InvariantCulture))];
}
