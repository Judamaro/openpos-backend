// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Tests;

public sealed class SupplierTests
{
    private static Supplier Create(string? name = "Andina", string? taxId = "900.123.456-7") =>
        Supplier.Create(Guid.CreateVersion7(), name, taxId, "and", null, null, 0, null).Value;

    [Theory]
    [InlineData("900.123.456-7", "900123456-7")]
    [InlineData(" 900 123 ", "900123")]
    [InlineData("abc.1", "ABC1")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void NormalizeTaxId_RemovesSpacesAndDotsAndUppercases(string? input, string? expected)
    {
        Assert.Equal(expected, Supplier.NormalizeTaxId(input));
    }

    [Fact]
    public void Create_UppercasesTheCodeAndStartsActive()
    {
        var supplier = Create();

        Assert.Equal("AND", supplier.Code);
        Assert.Equal(SupplierStatus.Active, supplier.Status);
        Assert.Equal("900123456-7", supplier.TaxIdNormalized);
    }

    [Fact]
    public void Create_RejectsEmptyNamesAndBadTerms()
    {
        Assert.True(Supplier.Create(Guid.NewGuid(), " ", null, null, null, null, 0, null).IsFailure);
        Assert.True(Supplier.Create(Guid.NewGuid(), "X", null, null, null, null, 366, null).IsFailure);
        Assert.True(Supplier.Create(Guid.NewGuid(), "X", null, null, null, null, -1, null).IsFailure);
    }

    [Fact]
    public void Update_LeavesNullsClearsEmptiesAndReportsChanges()
    {
        var supplier = Create();

        var result = supplier.Update(new SupplierPatch(null, "", null, "a@b.co", null, 15, null, "INACTIVE"), out var changed);

        Assert.True(result.IsSuccess);
        Assert.Equal("Andina", supplier.Name);
        Assert.Null(supplier.TaxId);
        Assert.Equal(SupplierStatus.Inactive, supplier.Status);
        Assert.Contains("email", changed);
        Assert.Contains("status", changed);
    }

    [Fact]
    public void Update_RejectsUnknownStatuses()
    {
        var supplier = Create();

        Assert.True(supplier.Update(new SupplierPatch(null, null, null, null, null, null, null, "1"), out _).IsFailure);
        Assert.True(supplier.Update(new SupplierPatch(null, null, null, null, null, null, null, "BOGUS"), out _).IsFailure);
    }
}
