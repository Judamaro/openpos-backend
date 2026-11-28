// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class ValueObjectTests
{
    [Theory]
    [InlineData("3001234567", "+573001234567")]
    [InlineData("300 123 4567", "+573001234567")]
    [InlineData("(300) 123-4567", "+573001234567")]
    [InlineData("03001234567", "+573001234567")]
    [InlineData("+57 300 123 4567", "+573001234567")]
    [InlineData("0057 300 123 4567", "+573001234567")]
    [InlineData("+1 (415) 555-2671", "+14155552671")]
    public void Create_WithPhoneNumber_NormalizesToE164(string input, string expected) =>
        Assert.Equal(expected, PhoneNumber.Create(input).Value.E164);

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("+0123456789")]
    [InlineData("+1234567890123456789")]
    public void Create_WithInvalidPhoneNumber_ReturnsFailure(string input) => Assert.True(PhoneNumber.Create(input).IsFailure);

    [Fact]
    public void Create_WithCustomCountryCode_UsesIt() =>
        Assert.Equal("+14155552671", PhoneNumber.Create("4155552671", "1").Value.E164);

    [Theory]
    [InlineData("  Ana@Example.COM ", "ana@example.com")]
    [InlineData("a.b+c@sub.example.org", "a.b+c@sub.example.org")]
    public void Create_WithValidEmail_NormalizesIt(string input, string expected) => Assert.Equal(expected, Email.Create(input).Value.Value);

    [Theory]
    [InlineData("")]
    [InlineData("no-at")]
    [InlineData("a@b")]
    [InlineData("a@@b.com")]
    [InlineData("a b@c.com")]
    [InlineData("@c.com")]
    public void Create_WithInvalidEmail_ReturnsFailure(string input) => Assert.True(Email.Create(input).IsFailure);

    [Fact]
    public void Add_WithDifferentCurrencies_Throws()
    {
        var cop = CurrencyCode.Of("COP");
        var usd = CurrencyCode.Of("USD");
        Assert.Equal(150m, (new Money(100m, cop) + new Money(50m, cop)).Amount);
        Assert.Throws<DomainException>(() => new Money(1m, cop) + new Money(1m, usd));
    }

    [Theory]
    [InlineData("cop", true)]
    [InlineData("COP ", true)]
    [InlineData("CO", false)]
    [InlineData("C0P", false)]
    public void Create_WithCurrencyCode_RequiresThreeLetters(string code, bool valid) => Assert.Equal(valid, CurrencyCode.Create(code).IsSuccess);

    [Fact]
    public void Create_WithMoreThanThreeDecimals_ReturnsFailure()
    {
        Assert.True(Quantity.Create(1.123m).IsSuccess);
        Assert.True(Quantity.Create(1.1234m).IsFailure);
    }

    [Theory]
    [InlineData("10", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    [InlineData("-1", false)]
    [InlineData("12.345", false)]
    public void Create_WithPercentage_RequiresRangeAndTwoDecimals(string value, bool valid) =>
        Assert.Equal(valid, Percentage.Create(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).IsSuccess);

    [Fact]
    public void Equals_WithDifferentCase_ReturnsTrue()
    {
        Assert.Equal(Sku.Create("BEB-0042").Value, Sku.Create("beb-0042").Value);
        Assert.True(Sku.Create(" ").IsFailure);
    }
}
