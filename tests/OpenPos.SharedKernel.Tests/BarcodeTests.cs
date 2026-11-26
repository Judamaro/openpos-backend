// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.SharedKernel.Tests;

public sealed class BarcodeTests
{
    [Theory]
    [InlineData("7702004003508")]
    [InlineData("4006381333931")]
    [InlineData("5901234123457")]
    public void Valid_EAN13(string code) => Barcode.IsValidEan13(code).ShouldBeTrue();

    [Theory]
    [InlineData("7702004003509")]
    [InlineData("770200400350")]
    [InlineData("770200400350A")]
    public void Invalid_EAN13(string code) => Barcode.IsValidEan13(code).ShouldBeFalse();

    [Theory]
    [InlineData("96385074")]
    [InlineData("73513537")]
    public void Valid_EAN8(string code) => Barcode.IsValidEan8(code).ShouldBeTrue();

    [Theory]
    [InlineData("96385075")]
    [InlineData("9638507")]
    public void Invalid_EAN8(string code) => Barcode.IsValidEan8(code).ShouldBeFalse();

    [Theory]
    [InlineData("036000291452")]
    [InlineData("042100005264")]
    public void Valid_UPCA(string code) => Barcode.IsValidUpcA(code).ShouldBeTrue();

    [Theory]
    [InlineData("036000291453")]
    [InlineData("03600029145")]
    public void Invalid_UPCA(string code) => Barcode.IsValidUpcA(code).ShouldBeFalse();

    [Fact]
    public void Create_infers_the_symbology_and_validates_the_check_digit()
    {
        Barcode.Create("7702004003508").Value.Symbology.ShouldBe(BarcodeSymbology.Ean13);
        Barcode.Create("96385074").Value.Symbology.ShouldBe(BarcodeSymbology.Ean8);
        Barcode.Create("036000291452").Value.Symbology.ShouldBe(BarcodeSymbology.UpcA);
        Barcode.Create("ABC-123").Value.Symbology.ShouldBe(BarcodeSymbology.Code128);

        var invalid = Barcode.Create("7702004003509");
        invalid.IsFailure.ShouldBeTrue();
        invalid.Error.Code.ShouldBe(ErrorCodes.BarcodeChecksumInvalid);
    }

    [Fact]
    public void Internal_codes_are_not_checksummed() =>
        Barcode.Create("12345", BarcodeSymbology.Internal).IsSuccess.ShouldBeTrue();
}
