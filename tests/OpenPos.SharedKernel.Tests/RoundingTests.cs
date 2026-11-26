// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.ValueObjects;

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
    public void HalfUp_rounds_midpoints_away_from_zero(string value, int minorUnits, string expected) =>
        Rounding.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), minorUnits, RoundingMode.HalfUp).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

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
    public void HalfEven_rounds_midpoints_to_even(string value, int minorUnits, string expected) =>
        Rounding.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), minorUnits, RoundingMode.HalfEven).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("11930", "50", "11950")]
    [InlineData("11920", "50", "11900")]
    [InlineData("11925", "50", "11950")]
    [InlineData("11975", "50", "12000")]
    [InlineData("-11930", "50", "-11950")]
    [InlineData("100.30", "0.25", "100.25")]
    public void Rounds_to_an_increment(string value, string increment, string expected) =>
        Rounding.RoundToIncrement(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(increment, System.Globalization.CultureInfo.InvariantCulture), RoundingMode.HalfUp).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Increment_rounding_uses_the_requested_mode_at_midpoints() =>
        (Rounding.RoundToIncrement(125m, 50m, RoundingMode.HalfUp), Rounding.RoundToIncrement(125m, 50m, RoundingMode.HalfEven))
            .ShouldBe((150m, 100m));

    [Fact]
    public void Increment_must_be_positive() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Rounding.RoundToIncrement(10m, 0m, RoundingMode.HalfUp));

    [Fact]
    public void Money_rounds_to_currency_minor_units()
    {
        var usd = CurrencyCode.Of("usd");
        new Money(0.565m, usd).Round(2, RoundingMode.HalfUp).Amount.ShouldBe(0.57m);
        new Currency(CurrencyCode.Of("KWD"), 3).Round(1.2345m, RoundingMode.HalfEven).ShouldBe(1.234m);
    }
}
