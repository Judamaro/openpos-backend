// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class RoundingTests
{
    [Theory]
    [InlineData("2.5", 0, "3")]
    [InlineData("3.5", 0, "4")]
    [InlineData("-2.5", 0, "-3")]
    [InlineData("-3.5", 0, "-4")]
    [InlineData("0.49", 0, "0")]
    [InlineData("1.005", 2, "1.01")]
    [InlineData("-1.005", 2, "-1.01")]
    [InlineData("2.0005", 3, "2.001")]
    [InlineData("0.5", 0, "1")]
    public void Round_WithHalfUpAtMidpoint_RoundsAwayFromZero(string value, int minorUnits, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Rounding.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), minorUnits, RoundingMode.HalfUp));

    [Theory]
    [InlineData("2.5", 0, "2")]
    [InlineData("3.5", 0, "4")]
    [InlineData("-2.5", 0, "-2")]
    [InlineData("-3.5", 0, "-4")]
    [InlineData("1.005", 2, "1.00")]
    [InlineData("1.015", 2, "1.02")]
    [InlineData("-1.015", 2, "-1.02")]
    [InlineData("2.0005", 3, "2.000")]
    [InlineData("2.0015", 3, "2.002")]
    public void Round_WithHalfEvenAtMidpoint_RoundsToEven(string value, int minorUnits, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Rounding.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), minorUnits, RoundingMode.HalfEven));

    [Theory]
    [InlineData("11930", "50", "11950")]
    [InlineData("11920", "50", "11900")]
    [InlineData("11925", "50", "11950")]
    [InlineData("11975", "50", "12000")]
    [InlineData("-11930", "50", "-11950")]
    [InlineData("100.30", "0.25", "100.25")]
    public void RoundToIncrement_WithIncrement_RoundsToNearestMultiple(string value, string increment, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Rounding.RoundToIncrement(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(increment, System.Globalization.CultureInfo.InvariantCulture), RoundingMode.HalfUp));

    [Fact]
    public void RoundToIncrement_AtMidpoint_UsesRequestedMode() =>
        Assert.Equal((150m, 100m), (Rounding.RoundToIncrement(125m, 50m, RoundingMode.HalfUp), Rounding.RoundToIncrement(125m, 50m, RoundingMode.HalfEven)));

    [Fact]
    public void RoundToIncrement_WithNonPositiveIncrement_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Rounding.RoundToIncrement(10m, 0m, RoundingMode.HalfUp));

    [Fact]
    public void Round_WithCurrencyMinorUnits_RoundsToMinorUnits()
    {
        var usd = CurrencyCode.Of("usd");
        Assert.Equal(0.57m, new Money(0.565m, usd).Round(2, RoundingMode.HalfUp).Amount);
        Assert.Equal(1.234m, new Currency(CurrencyCode.Of("KWD"), 3).Round(1.2345m, RoundingMode.HalfEven));
    }
}
