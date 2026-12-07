// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>OFF-02 RN-6: the coherence check of the document of an offline sale.</summary>
public sealed class OfflineSaleValidatorTests
{
    private static readonly Guid Variant = Guid.NewGuid();

    private static OfflineSaleLine Line(decimal unit = 1000m, decimal quantity = 2m, decimal gross = -1m, decimal net = -1m, decimal tax = 0m, decimal total = -1m, string? discountType = null, decimal? discountValue = null, decimal discountAmount = 0m, decimal share = 0m, IReadOnlyList<OfflineSaleTax>? taxes = null)
    {
        var g = gross < 0 ? unit * quantity : gross;
        var n = net < 0 ? g - discountAmount - share : net;
        return new OfflineSaleLine(Guid.NewGuid(), Variant, quantity, unit, false, discountType, discountValue, null, null, g, discountAmount, share, n, tax, total < 0 ? n + tax : total, taxes ?? [], null);
    }

    private static OfflineSale Sale(IReadOnlyList<OfflineSaleLine>? lines = null, OfflineSaleTotals? totals = null, IReadOnlyList<OfflineSalePayment>? payments = null, OfflineSaleDiscount? discount = null)
    {
        var items = lines ?? [Line()];
        var computed = totals ?? new OfflineSaleTotals(items.Sum(l => l.NetAmount), items.Sum(l => l.DiscountAmount + l.DocumentDiscountShare), items.Sum(l => l.TaxAmount), items.Sum(l => l.Total), 0m);
        return new OfflineSale(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "OFF-1", null, "v1", items, discount, null, computed, payments ?? [new OfflineSalePayment(null, Guid.NewGuid(), computed.Total, computed.Total, null, null, null)], null);
    }

    private static string? Detail(Result result) => result.IsFailure ? result.Error.Detail : null;

    private static Result Check(OfflineSale sale, int minor = 0) => OfflineSaleValidator.Validate(sale, minor, RoundingMode.HalfUp);

    [Fact]
    public void Validate_ACoherentSale_Passes() => Assert.True(Check(Sale()).IsSuccess);

    [Fact]
    public void Validate_ALineWhoseGrossIsNotPriceTimesQuantity_FailsWithSaleInvalid()
    {
        var result = Check(Sale([Line(gross: 1999m, net: 1999m)]));

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.SaleInvalid, result.Error.Code);
        Assert.Contains("gross_amount", Detail(result));
    }

    [Fact]
    public void Validate_TotalsThatDoNotAddUp_Fail()
    {
        var lines = new[] { Line() };

        var subtotal = Check(Sale(lines, new OfflineSaleTotals(1m, 0m, 0m, 2000m, 0m)));
        var total = Check(Sale(lines, new OfflineSaleTotals(2000m, 0m, 0m, 2001m, 0m)));
        var tax = Check(Sale(lines, new OfflineSaleTotals(2000m, 0m, 5m, 2000m, 0m)));

        Assert.Contains("subtotal", Detail(subtotal));
        Assert.Contains("total", Detail(total));
        Assert.Contains("tax_total", Detail(tax));
    }

    [Fact]
    public void Validate_AmountsWithMoreDecimalsThanTheCurrency_Fail()
    {
        var result = Check(Sale([Line(unit: 10.5m, quantity: 1m)]), minor: 0);

        Assert.True(result.IsFailure);
        Assert.True(Check(Sale([Line(unit: 10.5m, quantity: 1m)]), minor: 2).IsSuccess);
    }

    [Fact]
    public void Validate_ALineDiscount_MustMatchItsTypeAndValue()
    {
        var good = Line(unit: 1000m, quantity: 1m, discountType: "PERCENT", discountValue: 10m, discountAmount: 100m);
        var wrong = Line(unit: 1000m, quantity: 1m, discountType: "PERCENT", discountValue: 10m, discountAmount: 90m);
        var overAHundred = Line(unit: 1000m, quantity: 1m, discountType: "PERCENT", discountValue: 150m, discountAmount: 1000m);

        Assert.True(Check(Sale([good])).IsSuccess);
        Assert.Contains("discount_amount", Detail(Check(Sale([wrong]))));
        Assert.True(Check(Sale([overAHundred])).IsFailure);
    }

    [Fact]
    public void Validate_TaxesMustSumToTheTaxAmount_AndTotalIsNetPlusTax()
    {
        var tax = new OfflineSaleTax(Guid.NewGuid(), "IVA", "PERCENT", 19m, false, null, 2000m, 380m);

        Assert.True(Check(Sale([Line(tax: 380m, taxes: [tax])])).IsSuccess);
        Assert.Contains("tax_amount", Detail(Check(Sale([Line(tax: 100m, taxes: [tax])]))));
        Assert.Contains("total", Detail(Check(Sale([Line(tax: 380m, total: 2000m, taxes: [tax])]))));
        Assert.Contains("PERCENT or FIXED_PER_UNIT", Detail(Check(Sale([Line(tax: 380m, taxes: [tax with { Type = "OTHER" }])]))));
    }

    [Fact]
    public void Validate_PricesIncludingTax_AcceptTheNetAmountWithTheTaxTakenOut()
    {
        var tax = new OfflineSaleTax(Guid.NewGuid(), "IVA", "PERCENT", 19m, false, null, 1681m, 319m);
        var line = new OfflineSaleLine(Guid.NewGuid(), Variant, 2m, 1000m, false, null, null, null, null, 2000m, 0m, 0m, 1681m, 319m, 2000m, [tax], null);

        Assert.True(Check(Sale([line])).IsSuccess);
    }

    [Fact]
    public void Validate_PaymentsThatDoNotCoverTheTotal_Fail()
    {
        var short_ = Sale(payments: [new OfflineSalePayment(null, Guid.NewGuid(), 1999m, 1999m, null, null, null)]);
        var covered = Sale(payments: [new OfflineSalePayment(null, Guid.NewGuid(), 1000m, null, null, null, null), new OfflineSalePayment(null, Guid.NewGuid(), 1000m, null, null, null, null)]);

        Assert.Contains("cover", Detail(Check(short_)));
        Assert.True(Check(covered).IsSuccess);
    }

    [Fact]
    public void Validate_NoLinesNoPaymentsOrADuplicatedLineId_Fail()
    {
        var line = Line();

        Assert.Contains("no lines", Detail(Check(Sale([]))));
        Assert.Contains("no payments", Detail(Check(Sale(payments: []))));
        Assert.Contains("unique", Detail(Check(Sale([line, line]))));
    }

    [Fact]
    public void Validate_ADocumentDiscountShareWithoutADocumentDiscount_Fails()
    {
        var shared = Line(unit: 1000m, quantity: 1m, share: 100m);

        Assert.Contains("document discount", Detail(Check(Sale([shared]))));
        Assert.True(Check(Sale([shared], discount: new OfflineSaleDiscount("AMOUNT", 100m, null))).IsSuccess);
    }

    [Theory]
    [InlineData("PERCENT", true)]
    [InlineData("amount", true)]
    [InlineData("Percent", true)]
    [InlineData("OTHER", false)]
    [InlineData(null, false)]
    public void TryKind_AcceptsTheTwoKindsInAnyCasing(string? value, bool expected) => Assert.Equal(expected, OfflineSaleValidator.TryKind(value, out _));
}
