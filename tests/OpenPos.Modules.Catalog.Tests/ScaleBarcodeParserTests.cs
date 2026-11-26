// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Catalog.Domain;

namespace OpenPos.Modules.Catalog.Tests;

public sealed class ScaleBarcodeParserTests
{
    private static string WithCheckDigit(string twelve)
    {
        var sum = 0;
        var weight = 3;
        for (var i = twelve.Length - 1; i >= 0; i--)
        {
            sum += (twelve[i] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }

        return twelve + ((10 - (sum % 10)) % 10);
    }

    private readonly ScaleBarcodeParser _parser = new(ScaleBarcodeLayout.Default);

    [Fact]
    public void Price_prefix_embeds_the_price_in_whole_units()
    {
        var code = WithCheckDigit("201234501250");
        var reading = _parser.TryParse(code);

        reading.ShouldNotBeNull();
        reading.ItemKey.ShouldBe("2012345");
        reading.EmbeddedPrice.ShouldBe(1250m);
        reading.EmbeddedQuantity.ShouldBeNull();
    }

    [Fact]
    public void Weight_prefix_embeds_grams_as_three_decimals()
    {
        var reading = _parser.TryParse(WithCheckDigit("261234501250"));

        reading.ShouldNotBeNull();
        reading.EmbeddedQuantity.ShouldBe(1.250m);
        reading.EmbeddedPrice.ShouldBeNull();
    }

    [Theory]
    [InlineData("7702004003508")]
    [InlineData("2012345")]
    [InlineData("20123450125")]
    [InlineData("abcdefghijklm")]
    [InlineData("")]
    public void Codes_that_are_not_scale_barcodes_are_rejected(string code) => _parser.TryParse(code).ShouldBeNull();

    [Fact]
    public void A_wrong_check_digit_is_rejected_unless_validation_is_off()
    {
        var good = WithCheckDigit("201234501250");
        var bad = good[..12] + ((good[12] - '0' + 1) % 10);

        _parser.TryParse(bad).ShouldBeNull();
        new ScaleBarcodeParser(ScaleBarcodeLayout.Default with { ValidateCheckDigit = false }).TryParse(bad).ShouldNotBeNull();
    }

    [Fact]
    public void Prefixes_and_decimals_are_configurable()
    {
        var layout = new ScaleBarcodeLayout([new ScalePrefix("29", ScaleValueKind.Price, 2)]);
        var reading = new ScaleBarcodeParser(layout).TryParse(WithCheckDigit("290000100999"));

        reading.ShouldNotBeNull();
        reading.EmbeddedPrice.ShouldBe(9.99m);
        new ScaleBarcodeParser(layout).TryParse(WithCheckDigit("201234501250")).ShouldBeNull();
    }
}
