// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class ColombianNitTests
{
    [Theory]
    [InlineData("800197268", 4)] // DIAN
    [InlineData("890900608", 9)]
    [InlineData("860034313", 7)]
    [InlineData("899999999", 1)]
    [InlineData("900123456", 8)]
    [InlineData("901234567", 7)]
    [InlineData("1017654321", 9)]
    [InlineData("123456", 3)]
    public void CheckDigit_WithDianBody_FollowsTheDianAlgorithm(string body, int expected) =>
        Assert.Equal(expected, ColombianNit.CheckDigit(body));

    [Theory]
    [InlineData("800197268-4", "800197268-4")]
    [InlineData("8001972684", "800197268-4")]
    [InlineData("800.197.268-4", "800197268-4")]
    [InlineData("  800 197 268 - 4 ", "800197268-4")]
    [InlineData("900123456-8", "900123456-8")]
    public void TryNormalize_WithValidNit_ReturnsHyphenForm(string input, string expected) =>
        Assert.Equal(expected, ColombianNit.TryNormalize(input));

    [Theory]
    [InlineData("900123456-7")] // the example of the brief: wrong digit (it is 8)
    [InlineData("800197268-5")]
    [InlineData("8001972685")]
    [InlineData("12345")]
    [InlineData("abc-1")]
    [InlineData("800197268-44")]
    [InlineData("80019726-84-1")]
    [InlineData("")]
    [InlineData(null)]
    public void TryNormalize_WithInvalidNit_ReturnsNull(string? input) => Assert.Null(ColombianNit.TryNormalize(input));

    [Fact]
    public void Validate_WithWrongCheckDigit_ReturnsInvalidTaxIdAndOnlyAppliesToColombia()
    {
        var validator = new ColombiaTaxIdValidator();

        Assert.True(validator.AppliesTo("co"));
        Assert.False(validator.AppliesTo("US"));
        Assert.Equal("900123456-8", validator.Validate("CO", "900123456-8").Value);
        Assert.Equal(ErrorCodes.InvalidTaxId, validator.Validate("CO", "900123456-7").Error.Code);
    }

    [Fact]
    public void Validate_WithSeveralValidators_UsesTheHighestPriorityThatApplies()
    {
        ITaxIdValidator[] validators = [new PassThroughTaxIdValidator(), new ColombiaTaxIdValidator(), new FixedValidator(500, "MX", "plugin-" )];

        Assert.Equal(ErrorCodes.InvalidTaxId, TaxIdValidation.Validate(validators, "CO", "900123456-7").Error.Code);
        Assert.Equal("12-3456789", TaxIdValidation.Validate(validators, "US", " 12-3456789 ").Value);
        Assert.Equal("plugin-abc", TaxIdValidation.Validate(validators, "MX", "abc").Value);
        Assert.Equal("X", TaxIdValidation.Validate([], "ES", "X").Value);
    }

    private sealed class FixedValidator(int priority, string country, string prefix) : ITaxIdValidator
    {
        public int Priority => priority;

        public bool AppliesTo(string countryCode) => countryCode == country;

        public Result<string> Validate(string countryCode, string taxId) => prefix + taxId;
    }
}
