// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class BarcodeTests
{
    [Theory]
    [InlineData("7702004003508")]
    [InlineData("4006381333931")]
    [InlineData("5901234123457")]
    public void IsValidEan13_WithValidCode_ReturnsTrue(string code) => Assert.True(Barcode.IsValidEan13(code));

    [Theory]
    [InlineData("7702004003509")]
    [InlineData("770200400350")]
    [InlineData("770200400350A")]
    public void IsValidEan13_WithInvalidCode_ReturnsFalse(string code) => Assert.False(Barcode.IsValidEan13(code));

    [Theory]
    [InlineData("96385074")]
    [InlineData("73513537")]
    public void IsValidEan8_WithValidCode_ReturnsTrue(string code) => Assert.True(Barcode.IsValidEan8(code));

    [Theory]
    [InlineData("96385075")]
    [InlineData("9638507")]
    public void IsValidEan8_WithInvalidCode_ReturnsFalse(string code) => Assert.False(Barcode.IsValidEan8(code));

    [Theory]
    [InlineData("036000291452")]
    [InlineData("042100005264")]
    public void IsValidUpcA_WithValidCode_ReturnsTrue(string code) => Assert.True(Barcode.IsValidUpcA(code));

    [Theory]
    [InlineData("036000291453")]
    [InlineData("03600029145")]
    public void IsValidUpcA_WithInvalidCode_ReturnsFalse(string code) => Assert.False(Barcode.IsValidUpcA(code));

    [Fact]
    public void Create_WithoutSymbology_InfersSymbologyAndValidatesCheckDigit()
    {
        Assert.Equal(BarcodeSymbology.Ean13, Barcode.Create("7702004003508").Value.Symbology);
        Assert.Equal(BarcodeSymbology.Ean8, Barcode.Create("96385074").Value.Symbology);
        Assert.Equal(BarcodeSymbology.UpcA, Barcode.Create("036000291452").Value.Symbology);
        Assert.Equal(BarcodeSymbology.Code128, Barcode.Create("ABC-123").Value.Symbology);

        var invalid = Barcode.Create("7702004003509");
        Assert.True(invalid.IsFailure);
        Assert.Equal(ErrorCodes.BarcodeChecksumInvalid, invalid.Error.Code);
    }

    [Fact]
    public void Create_WithInternalSymbology_SkipsChecksum() =>
        Assert.True(Barcode.Create("12345", BarcodeSymbology.Internal).IsSuccess);
}
