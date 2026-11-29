// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

public sealed class NormalizationTests
{
    [Theory]
    [InlineData("300 123 4567", "+573001234567")]
    [InlineData("3001234567", "+573001234567")]
    [InlineData("(300) 123-4567", "+573001234567")]
    [InlineData("+57 300 123 4567", "+573001234567")]
    [InlineData("03001234567", "+573001234567")]
    [InlineData("+1 415 555 2671", "+14155552671")]
    [InlineData("00 34 612 345 678", "+34612345678")]
    public void Phones_are_normalized_to_E164_with_57_by_default(string input, string expected) =>
        Assert.Equal(expected, CustomerInputNormalizer.Phone(input).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_phone_clears_the_field(string? input) => Assert.Null(CustomerInputNormalizer.Phone(input).Value);

    [Theory]
    [InlineData("abc")]
    [InlineData("12")]
    [InlineData("300-ABC-4567")]
    public void An_implausible_phone_is_rejected(string input) => Assert.True(CustomerInputNormalizer.Phone(input).IsFailure);

    [Fact]
    public void Emails_are_lower_cased_and_trimmed()
    {
        Assert.Equal("ana.perez@example.com", CustomerInputNormalizer.EmailAddress("  Ana.Perez@Example.COM ").Value);
        Assert.Null(CustomerInputNormalizer.EmailAddress("").Value);
        Assert.True(CustomerInputNormalizer.EmailAddress("no-at-sign").IsFailure);
    }

    [Fact]
    public void Lock_keys_cover_only_the_values_that_are_present()
    {
        Assert.Empty(CustomerInputNormalizer.LockKeys(null, null, null, null));
        Assert.Equal(3, CustomerInputNormalizer.LockKeys("CC", "123456", "+573001234567", "a@b.co").Count);
    }
}
