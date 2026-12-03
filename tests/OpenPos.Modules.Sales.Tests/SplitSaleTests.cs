// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>POS-05: the split of a DRAFT sale into child sales, the quantity rules and the proration of AMOUNT discounts.</summary>
public sealed class SplitSaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static readonly TaxRuleInput Iva19 = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "IVA 19%", TaxRateType.Percent, 19m, false, "01");

    private static Sale NewSale(int minor = 0, bool included = false) =>
        Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "XXX", minor, RoundingMode.HalfUp, included), Now).Value;

    private static LineSpec Spec(string name, decimal price, SellBy sellBy = SellBy.Unit, bool noDiscount = false, bool overridden = false, params TaxRuleInput[] taxes) =>
        new(Guid.NewGuid(), name, name, price, overridden, sellBy, null, noDiscount, taxes.Length == 0 ? TaxProfileSnapshot.None : new TaxProfileSnapshot(Guid.NewGuid(), "IVA", "DEFAULT", taxes));

    private static SaleLine Add(Sale sale, LineSpec spec, decimal quantity) => sale.AddLine(spec, quantity, Now).Value;

    private static SplitPart Part(params (SaleLine Line, decimal Quantity)[] items) =>
        new([.. items.Select(item => new SplitLineQuantity(item.Line.Id, item.Quantity))]);

    [Fact]
    public void Split_TwoAccounts_CreatesTwoDraftChildrenAndMarksTheParentSplit()
    {
        var sale = NewSale();
        sale.SetNote("Mesa 7", Now);
        var beer = Add(sale, Spec("Cerveza", 5000m), 3m);
        var burger = Add(sale, Spec("Hamburguesa", 18000m), 1m);
        var cashier = Guid.NewGuid();
        var later = Now.AddMinutes(30);

        var result = sale.Split([Part((beer, 2m)), Part((beer, 1m), (burger, 1m))], cashier, later);

        Assert.True(result.IsSuccess);
        var children = result.Value;
        Assert.Equal(SaleStatus.Split, sale.Status);
        Assert.Equal(children.Select(child => child.Id), sale.SplitInto);
        Assert.Equal(later, sale.LastActivityAt);
        Assert.All(children, child =>
        {
            Assert.Equal(SaleStatus.Draft, child.Status);
            Assert.Equal(sale.Id, child.SplitFromId);
            Assert.Equal(sale.RegisterId, child.RegisterId);
            Assert.Equal(sale.TerminalId, child.TerminalId);
            Assert.Equal(sale.CashSessionId, child.CashSessionId);
            Assert.Equal(sale.CustomerId, child.CustomerId);
            Assert.Equal(sale.BranchId, child.BranchId);
            Assert.Equal("Mesa 7", child.Note);
            Assert.Equal(cashier, child.CashierId);
            Assert.Empty(child.SplitInto);
        });
        Assert.Equal(10000m, children[0].Total);
        Assert.Single(children[0].Lines);
        Assert.Equal(2m, children[0].Lines[0].Quantity);
        Assert.Equal(23000m, children[1].Total);
        Assert.Equal(new[] { 1m, 1m }, children[1].Lines.Select(line => line.Quantity));
        Assert.Equal(sale.Total, children.Sum(child => child.Total));
    }

    [Fact]
    public void Split_Lines_KeepUnitPriceOverrideNoteAndTaxes()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cafe", 4200m, overridden: true, taxes: Iva19), 2m);
        sale.SetLineNote(line.Id, "sin azucar", Now);
        var other = Add(sale, Spec("Pan", 1000m), 1m);

        var children = sale.Split([Part((line, 1m)), Part((line, 1m), (other, 1m))], Guid.NewGuid(), Now).Value;

        Assert.All(children.SelectMany(child => child.Lines).Where(portion => portion.Sku == "Cafe"), portion =>
        {
            Assert.Equal(4200m, portion.UnitPrice);
            Assert.True(portion.UnitPriceOverridden);
            Assert.Equal("sin azucar", portion.Note);
            Assert.Equal("IVA 19%", portion.Taxes.Single().Name);
            Assert.Equal(4998m, portion.Total);
            Assert.NotEqual(line.Id, portion.Id);
        });
        Assert.Equal(sale.TaxTotal, children.Sum(child => child.TaxTotal));
    }

    [Fact]
    public void Split_WithUnassignedQuantity_ReturnsSplitIncompleteWithTheLines()
    {
        var sale = NewSale();
        var beer = Add(sale, Spec("Cerveza", 5000m), 3m);
        var burger = Add(sale, Spec("Hamburguesa", 18000m), 1m);

        var result = sale.Split([Part((beer, 1m), (burger, 1m)), Part((beer, 1m))], Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.SplitIncomplete, result.Error.Code);
        var lines = Assert.IsAssignableFrom<System.Collections.IEnumerable>(result.Error.Extensions!["lines"]).Cast<object>().ToList();
        var detail = Assert.Single(lines);
        Assert.Equal(beer.Id, detail.GetType().GetProperty("line_id")!.GetValue(detail));
        Assert.Equal("3.000", detail.GetType().GetProperty("quantity")!.GetValue(detail));
        Assert.Equal("2.000", detail.GetType().GetProperty("assigned")!.GetValue(detail));
        Assert.Equal(SaleStatus.Draft, sale.Status);
        Assert.Empty(sale.SplitInto);
    }

    [Fact]
    public void Split_WithOverAssignedQuantity_ReturnsSplitIncomplete()
    {
        var sale = NewSale();
        var beer = Add(sale, Spec("Cerveza", 5000m), 2m);

        var result = sale.Split([Part((beer, 2m)), Part((beer, 1m))], Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.SplitIncomplete, result.Error.Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public void Split_WithWrongNumberOfParts_ReturnsValidationFailed(int count)
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 12m);

        var result = sale.Split([.. Enumerable.Range(0, count).Select(_ => Part((line, 1m)))], Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }

    [Fact]
    public void Split_WithTenParts_Works()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 10m);

        var result = sale.Split([.. Enumerable.Range(0, 10).Select(_ => Part((line, 1m)))], Guid.NewGuid(), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(10, result.Value.Count);
        Assert.Equal(sale.Total, result.Value.Sum(child => child.Total));
    }

    [Fact]
    public void Split_WithEmptyPartRepeatedOrUnknownLine_ReturnsValidationFailed()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 2m);

        Assert.Equal(ErrorCodes.ValidationFailed, sale.Split([Part((line, 2m)), new SplitPart([])], Guid.NewGuid(), Now).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, sale.Split([Part((line, 1m), (line, 1m)), Part((line, 1m))], Guid.NewGuid(), Now).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, sale.Split([Part((line, 2m)), new SplitPart([new SplitLineQuantity(Guid.NewGuid(), 1m)])], Guid.NewGuid(), Now).Error.Code);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("0")]
    [InlineData("-1")]
    public void Split_WithBadQuantityOfUnitLine_ReturnsInvalidQuantity(string quantity)
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 3m);

        var result = sale.Split([Part((line, decimal.Parse(quantity, CultureInfo.InvariantCulture))), Part((line, 3m))], Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.InvalidQuantity, result.Error.Code);
    }

    [Fact]
    public void Split_WeightLine_AcceptsThreeDecimalsAndRejectsMore()
    {
        var sale = NewSale(2);
        var cheese = Add(sale, Spec("Queso", 20m, SellBy.Weight), 1.250m);

        var ok = sale.Split([Part((cheese, 0.500m)), Part((cheese, 0.750m))], Guid.NewGuid(), Now);
        Assert.True(ok.IsSuccess);
        Assert.Equal(new[] { 0.500m, 0.750m }, ok.Value.Select(child => child.Lines[0].Quantity));

        var other = NewSale(2);
        var line = Add(other, Spec("Queso", 20m, SellBy.Weight), 1.250m);
        var bad = other.Split([Part((line, 0.1234m)), Part((line, 1.1266m))], Guid.NewGuid(), Now);
        Assert.Equal(ErrorCodes.InvalidQuantity, bad.Error.Code);
    }

    [Fact]
    public void Split_WhenNotDraft_ReturnsNotEditable()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 2m);
        sale.Park(null, Guid.NewGuid(), 0, Now);

        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Split([Part((line, 1m)), Part((line, 1m))], Guid.NewGuid(), Now).Error.Code);
    }

    [Fact]
    public void Split_ParentThatWasSplit_CannotBeEditedOrSplitAgain()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 2m);
        sale.Split([Part((line, 1m)), Part((line, 1m))], Guid.NewGuid(), Now);

        Assert.False(sale.IsEditable);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Split([Part((line, 1m)), Part((line, 1m))], Guid.NewGuid(), Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Discard(Now).Error.Code);
    }

    [Fact]
    public void Split_PercentLineDiscount_IsCopiedToEveryPortionWithReasonAndAuthorizer()
    {
        var sale = NewSale();
        var line = Add(sale, Spec("Cerveza", 5000m), 4m);
        var supervisor = Guid.NewGuid();
        sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now);
        sale.AuthorizeLineDiscount(line.Id, supervisor);

        var children = sale.Split([Part((line, 1m)), Part((line, 3m))], Guid.NewGuid(), Now).Value;

        Assert.All(children.SelectMany(child => child.Lines), portion =>
        {
            Assert.Equal(DiscountKind.Percent, portion.DiscountType);
            Assert.Equal(10m, portion.DiscountValue);
            Assert.Equal("PROMOTION", portion.DiscountReasonCode);
            Assert.Equal(supervisor, portion.DiscountAuthorizedBy);
        });
        Assert.Equal(new[] { 4500m, 13500m }, children.Select(child => child.Total));
    }

    [Theory]
    [InlineData(0, 100, 3, "1,1,1", "34,33,33")]
    [InlineData(0, 100, 3, "2,1", "67,33")]
    [InlineData(2, 10, 3, "1,1,1", "3.34,3.33,3.33")]
    [InlineData(3, 1, 3, "1,1,1", "0.334,0.333,0.333")]
    public void Split_AmountLineDiscount_IsProratedByQuantityWithResidueOnTheLargest(int minor, double discount, int quantity, string partQuantities, string expected)
    {
        var sale = NewSale(minor);
        var line = Add(sale, Spec("Pan", 1000m), quantity);
        sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Amount, (decimal)discount), "PROMOTION", Now);
        var quantities = partQuantities.Split(',').Select(value => decimal.Parse(value, CultureInfo.InvariantCulture)).ToList();

        var children = sale.Split([.. quantities.Select(portion => Part((line, portion)))], Guid.NewGuid(), Now).Value;

        var shares = children.Select(child => child.Lines[0].DiscountValue!.Value).ToList();
        Assert.Equal(expected.Split(',').Select(value => decimal.Parse(value, CultureInfo.InvariantCulture)), shares);
        Assert.Equal((decimal)discount, shares.Sum());
        Assert.Equal(sale.DiscountTotal, children.Sum(child => child.DiscountTotal));
        Assert.Equal(sale.Total, children.Sum(child => child.Total));
    }

    [Fact]
    public void Split_PercentDocumentDiscount_IsCopiedToEveryChild()
    {
        var sale = NewSale();
        var beer = Add(sale, Spec("Cerveza", 5000m), 2m);
        var burger = Add(sale, Spec("Hamburguesa", 20000m), 1m);
        var supervisor = Guid.NewGuid();
        sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now);
        sale.AuthorizeDocumentDiscount(supervisor);

        var children = sale.Split([Part((beer, 2m)), Part((burger, 1m))], Guid.NewGuid(), Now).Value;

        Assert.All(children, child =>
        {
            Assert.Equal(DiscountKind.Percent, child.DocDiscountType);
            Assert.Equal(10m, child.DocDiscountValue);
            Assert.Equal("PROMOTION", child.DocDiscountReason);
            Assert.Equal(supervisor, child.DocDiscountAuthorizedBy);
        });
        Assert.Equal(new[] { 9000m, 18000m }, children.Select(child => child.Total));
        Assert.Equal(sale.Total, children.Sum(child => child.Total));
    }

    [Theory]
    [InlineData(0, 1000, "1000,2000,4000", "143,286,571")]
    [InlineData(0, 100, "1000,1000,1000", "34,33,33")]
    [InlineData(2, 10, "1000,1000,1000", "3.34,3.33,3.33")]
    [InlineData(3, 1, "1000,1000,1000", "0.334,0.333,0.333")]
    public void Split_AmountDocumentDiscount_IsProratedByTheNetOfEachChildWithResidueOnTheLargest(int minor, double discount, string prices, string expected)
    {
        var sale = NewSale(minor);
        var items = prices.Split(',').Select((price, index) => Add(sale, Spec($"P{index}", decimal.Parse(price, CultureInfo.InvariantCulture)), 1m)).ToList();
        sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, (decimal)discount), "PROMOTION", Now);
        var supervisor = Guid.NewGuid();
        sale.AuthorizeDocumentDiscount(supervisor);

        var children = sale.Split([.. items.Select(item => Part((item, 1m)))], Guid.NewGuid(), Now).Value;

        var shares = children.Select(child => child.DocDiscountValue!.Value).ToList();
        Assert.Equal(expected.Split(',').Select(value => decimal.Parse(value, CultureInfo.InvariantCulture)), shares);
        Assert.Equal((decimal)discount, shares.Sum());
        Assert.All(children, child =>
        {
            Assert.Equal(DiscountKind.Amount, child.DocDiscountType);
            Assert.Equal("PROMOTION", child.DocDiscountReason);
            Assert.Equal(supervisor, child.DocDiscountAuthorizedBy);
            Assert.Equal(child.DocDiscountValue, child.DocDiscountAmount);
        });
        Assert.Equal(sale.Total, children.Sum(child => child.Total));
    }

    [Fact]
    public void Split_AmountDocumentDiscount_SkipsChildrenWithoutDiscountableLines()
    {
        var sale = NewSale();
        var normal = Add(sale, Spec("Pan", 1000m), 1m);
        var locked = Add(sale, Spec("Licor", 1000m, noDiscount: true), 1m);
        sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, 100m), "PROMOTION", Now);

        var children = sale.Split([Part((normal, 1m)), Part((locked, 1m))], Guid.NewGuid(), Now).Value;

        Assert.Equal(100m, children[0].DocDiscountValue);
        Assert.Null(children[1].DocDiscountType);
        Assert.Equal(900m, children[0].Total);
        Assert.Equal(1000m, children[1].Total);
    }

    [Fact]
    public void Split_LineAndDocumentAmountDiscountsTogether_KeepTheSumOfDiscounts()
    {
        var sale = NewSale(2, true);
        var a = Add(sale, Spec("A", 33.33m, taxes: Iva19), 3m);
        var b = Add(sale, Spec("B", 12.5m), 2m);
        sale.SetLineDiscount(a.Id, new DiscountInput(DiscountKind.Amount, 10m), "PROMOTION", Now);
        sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, 7m), "PROMOTION", Now);

        var children = sale.Split([Part((a, 1m), (b, 1m)), Part((a, 2m), (b, 1m))], Guid.NewGuid(), Now).Value;

        Assert.Equal(10m, children.SelectMany(child => child.Lines).Where(line => line.Sku == "A").Sum(line => line.DiscountValue ?? 0m));
        Assert.Equal(7m, children.Sum(child => child.DocDiscountValue ?? 0m));
        Assert.Equal(sale.DiscountTotal, children.Sum(child => child.DiscountTotal));
        Assert.True(Math.Abs(sale.Total - children.Sum(child => child.Total)) <= 0.02m);
    }
}
