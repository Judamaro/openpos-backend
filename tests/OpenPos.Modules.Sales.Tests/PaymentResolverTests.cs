// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>The card brand of a payment is exactly one defined name, whatever its case.</summary>
public sealed class PaymentResolverTests
{
    [Theory]
    [InlineData("visa", CardBrand.Visa)]
    [InlineData("  AMEX ", CardBrand.Amex)]
    [InlineData("Mastercard", CardBrand.Mastercard)]
    public void TryParseBrand_WithADefinedName_ReturnsTheBrand(string value, CardBrand expected)
    {
        var parsed = PaymentResolver.TryParseBrand(value, out var brand);

        Assert.True(parsed);
        Assert.Equal(expected, brand);
    }

    [Theory]
    [InlineData("VISA,AMEX")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData("unknown")]
    public void TryParseBrand_WithCombinedNumericOrUnknownText_IsRejected(string value)
    {
        Assert.False(PaymentResolver.TryParseBrand(value, out _));
    }
}
