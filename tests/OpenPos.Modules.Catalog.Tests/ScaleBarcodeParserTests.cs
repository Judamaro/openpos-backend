// SPDX-License-Identifier: AGPL-3.0-or-later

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

        Assert.NotNull(reading);
        Assert.Equal("2012345", reading.ItemKey);
        Assert.Equal(1250m, reading.EmbeddedPrice);
        Assert.Null(reading.EmbeddedQuantity);
    }

    [Fact]
    public void Weight_prefix_embeds_grams_as_three_decimals()
    {
        var reading = _parser.TryParse(WithCheckDigit("261234501250"));

        Assert.NotNull(reading);
        Assert.Equal(1.250m, reading.EmbeddedQuantity);
        Assert.Null(reading.EmbeddedPrice);
    }

    [Theory]
    [InlineData("7702004003508")]
    [InlineData("2012345")]
    [InlineData("20123450125")]
    [InlineData("abcdefghijklm")]
    [InlineData("")]
    public void Codes_that_are_not_scale_barcodes_are_rejected(string code) => Assert.Null(_parser.TryParse(code));

    [Fact]
    public void A_wrong_check_digit_is_rejected_unless_validation_is_off()
    {
        var good = WithCheckDigit("201234501250");
        var bad = good[..12] + ((good[12] - '0' + 1) % 10);

        Assert.Null(_parser.TryParse(bad));
        Assert.NotNull(new ScaleBarcodeParser(ScaleBarcodeLayout.Default with { ValidateCheckDigit = false }).TryParse(bad));
    }

    [Fact]
    public void Prefixes_and_decimals_are_configurable()
    {
        var layout = new ScaleBarcodeLayout([new ScalePrefix("29", ScaleValueKind.Price, 2)]);
        var reading = new ScaleBarcodeParser(layout).TryParse(WithCheckDigit("290000100999"));

        Assert.NotNull(reading);
        Assert.Equal(9.99m, reading.EmbeddedPrice);
        Assert.Null(new ScaleBarcodeParser(layout).TryParse(WithCheckDigit("201234501250")));
    }
}
