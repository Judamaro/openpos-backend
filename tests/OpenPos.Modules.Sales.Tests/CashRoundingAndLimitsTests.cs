// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

public sealed class CashRoundingAndLimitsTests
{
    private static decimal D(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("11930", "50", RoundingMode.HalfUp, "20")]
    [InlineData("11920", "50", RoundingMode.HalfUp, "-20")]
    [InlineData("11925", "50", RoundingMode.HalfUp, "25")]
    [InlineData("11925", "50", RoundingMode.HalfEven, "-25")]
    [InlineData("12000", "50", RoundingMode.HalfUp, "0")]
    [InlineData("3.53", "0.05", RoundingMode.HalfUp, "0.02")]
    [InlineData("3.52", "0.05", RoundingMode.HalfUp, "-0.02")]
    [InlineData("100", "0", RoundingMode.HalfUp, "0")]
    public void Adjustment_WithIncrement_IsRoundedToIncrementMinusTotal(string total, string increment, RoundingMode mode, string expected) 
    {
        Assert.Equal(D(expected), CashRounding.Adjustment(D(total), D(increment), mode));
    }

    [Fact]
    public void Payable_WithoutIncrement_IsTheTotal()
    {
        Assert.Equal(0m, CashRounding.Adjustment(11930m, null, RoundingMode.HalfUp));
        Assert.Equal(11950m, CashRounding.Payable(11930m, 50m, RoundingMode.HalfUp));
        Assert.Equal(11930m, CashRounding.Payable(11930m, null, RoundingMode.HalfUp));
    }

    [Theory]
    [InlineData("10000", "9000", 0, 10.0)]
    [InlineData("10000", "10000", 0, 0.0)]
    [InlineData("0", "0", 0, 0.0)]
    [InlineData("6000", "5400", 0, 10.0)]
    public void EffectivePercent_WithGrossAndNet_IsOneMinusNetOverGross(string gross, string net, int _, double percent) 
    {
        Assert.Equal(percent, ((double)DiscountLimits.EffectivePercent(D(gross), D(net))), 4);
    }

    [Fact]
    public void Exceeds_PercentageAtTheLimit_IsFalseWhateverTheRounding()
    {
        for (var gross = 1; gross <= 5_000; gross += 7)
        {
            var discount = Rounding.Round(gross * 5m / 100m, 0, RoundingMode.HalfUp);
            Assert.False(DiscountLimits.Exceeds(gross, gross - discount, 5m, 0, RoundingMode.HalfUp, hasDocumentShare: false));
        }
    }

    [Fact]
    public void Exceeds_DiscountAboveLimit_IsTrue()
    {
        Assert.True(DiscountLimits.Exceeds(10000m, 8800m, 10m, 0, RoundingMode.HalfUp, false));
        Assert.False(DiscountLimits.Exceeds(10000m, 9000m, 10m, 0, RoundingMode.HalfUp, false));
        Assert.True(DiscountLimits.Exceeds(10000m, 8999m, 10m, 0, RoundingMode.HalfUp, false));
    }

    [Fact]
    public void Exceeds_WithDocumentShare_ToleratesOneMinorUnit()
    {
        Assert.False(DiscountLimits.Exceeds(10000m, 8999m, 10m, 0, RoundingMode.HalfUp, hasDocumentShare: true));
        Assert.True(DiscountLimits.Exceeds(10000m, 8998m, 10m, 0, RoundingMode.HalfUp, hasDocumentShare: true));
        Assert.False(DiscountLimits.Exceeds(10m, 8.99m, 10m, 2, RoundingMode.HalfUp, hasDocumentShare: true));
    }

    [Fact]
    public void EffectivePercent_WithLineAndDocumentDiscount_UsesFinalNet()
    {
        // 10 % on the line (1000) and 5 % of the document (450): effective 14.5 %.
        var result = PricingEngine.Calculate(new PricingRequest(
            [new PricingLineInput("a", 10000m, 1m, true, new DiscountInput(DiscountKind.Percent, 10m), [])],
            new DiscountInput(DiscountKind.Percent, 5m),
            false,
            0,
            RoundingMode.HalfUp));
        var line = result.Lines[0];
        Assert.Equal(14.5m, DiscountLimits.EffectivePercent(line.Gross, line.AmountAfterDiscounts));
        Assert.True(DiscountLimits.Exceeds(line.Gross, line.AmountAfterDiscounts, 10m, 0, RoundingMode.HalfUp, true));
        Assert.False(DiscountLimits.Exceeds(line.Gross, line.AmountAfterDiscounts, 15m, 0, RoundingMode.HalfUp, true));
    }
}
