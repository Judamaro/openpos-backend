// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.ValueObjects;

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
    public void Phone_numbers_are_normalized_to_E164(string input, string expected) =>
        PhoneNumber.Create(input).Value.E164.ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("+0123456789")]
    [InlineData("+1234567890123456789")]
    public void Invalid_phone_numbers_are_rejected(string input) => PhoneNumber.Create(input).IsFailure.ShouldBeTrue();

    [Fact]
    public void Phone_default_country_is_configurable() =>
        PhoneNumber.Create("4155552671", "1").Value.E164.ShouldBe("+14155552671");

    [Theory]
    [InlineData("  Ana@Example.COM ", "ana@example.com")]
    [InlineData("a.b+c@sub.example.org", "a.b+c@sub.example.org")]
    public void Valid_emails_are_normalized(string input, string expected) => Email.Create(input).Value.Value.ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("no-at")]
    [InlineData("a@b")]
    [InlineData("a@@b.com")]
    [InlineData("a b@c.com")]
    [InlineData("@c.com")]
    public void Invalid_emails_are_rejected(string input) => Email.Create(input).IsFailure.ShouldBeTrue();

    [Fact]
    public void Money_arithmetic_requires_the_same_currency()
    {
        var cop = CurrencyCode.Of("COP");
        var usd = CurrencyCode.Of("USD");
        (new Money(100m, cop) + new Money(50m, cop)).Amount.ShouldBe(150m);
        Should.Throw<DomainException>(() => new Money(1m, cop) + new Money(1m, usd));
    }

    [Theory]
    [InlineData("cop", true)]
    [InlineData("COP ", true)]
    [InlineData("CO", false)]
    [InlineData("C0P", false)]
    public void Currency_codes_are_three_letters(string code, bool valid) => CurrencyCode.Create(code).IsSuccess.ShouldBe(valid);

    [Fact]
    public void Quantity_allows_three_decimals_only()
    {
        Quantity.Create(1.123m).IsSuccess.ShouldBeTrue();
        Quantity.Create(1.1234m).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("10", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    [InlineData("-1", false)]
    [InlineData("12.345", false)]
    public void Percentage_is_between_zero_and_100_with_two_decimals(string value, bool valid) =>
        Percentage.Create(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).IsSuccess.ShouldBe(valid);

    [Fact]
    public void Sku_is_case_insensitive()
    {
        Sku.Create("beb-0042").Value.ShouldBe(Sku.Create("BEB-0042").Value);
        Sku.Create(" ").IsFailure.ShouldBeTrue();
    }
}
