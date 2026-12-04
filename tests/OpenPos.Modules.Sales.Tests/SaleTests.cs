// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>The sale aggregate: state machine, merge rule, quantity rules, discounts and the recalculation on every mutation.</summary>
public sealed class SaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly TaxRuleInput Iva19 = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "IVA 19%", TaxRateType.Percent, 19m, false, "01");

    private static Sale NewSale(bool included = false, int minor = 0)
    {
        var created = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", minor, RoundingMode.HalfUp, included), Now);
        Assert.True(created.IsSuccess);
        return created.Value;
    }

    private static LineSpec Spec(Guid? variant = null, decimal price = 1000m, SellBy sellBy = SellBy.Unit, bool noDiscount = false, bool overridden = false, params TaxRuleInput[] taxes) =>
        new(variant ?? Guid.NewGuid(), "SKU-1", "Gaseosa", price, overridden, sellBy, null, noDiscount, taxes.Length == 0 ? TaxProfileSnapshot.None : new TaxProfileSnapshot(Guid.NewGuid(), "IVA", "DEFAULT", taxes));

    [Fact]
    public void Create_WithValidData_ReturnsDraftPricedWithCurrentEngineVersion()
    {
        var sale = NewSale();
        Assert.Equal(SaleStatus.Draft, sale.Status);
        Assert.True(sale.IsEditable);
        Assert.Equal(PricingEngine.EngineVersion, sale.EngineVersion);
        Assert.Null(sale.TicketNumber);
        Assert.Equal(0m, sale.Total);
        Assert.Equal(Now, sale.LastActivityAt);
    }

    [Fact]
    public void Create_WithClientChosenId_KeepsItButRejectsEmpty()
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(id, Sale.Create(new NewSale(id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value.Id);
        Assert.Equal(ErrorCodes.ValidationFailed, Sale.Create(new NewSale(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Error.Code);
    }

    [Fact]
    public void AddLine_SameVariantTwice_AddsToQuantityOfOneLine()
    {
        var sale = NewSale();
        var variant = Guid.NewGuid();
        Assert.True(sale.AddLine(Spec(variant), 1m, Now).IsSuccess);
        Assert.True(sale.AddLine(Spec(variant), 1m, Now).IsSuccess);

        Assert.Single(sale.Lines);
        Assert.Equal(2m, sale.Lines[0].Quantity);
        Assert.Equal(2000m, sale.Total);
    }

    [Fact]
    public void AddLine_WithDifferentPriceDiscountOrNote_StartsNewLine()
    {
        var sale = NewSale();
        var variant = Guid.NewGuid();
        var first = sale.AddLine(Spec(variant), 1m, Now).Value;
        sale.AddLine(Spec(variant, price: 900m, overridden: true), 1m, Now);
        Assert.Equal(2, sale.Lines.Count);

        sale.SetLineDiscount(first.Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now);
        sale.AddLine(Spec(variant), 1m, Now);
        Assert.Equal(3, sale.Lines.Count);

        // The third line (no discount, no note) takes the next scan; a note makes it unmergeable.
        sale.AddLine(Spec(variant), 1m, Now);
        Assert.Equal(3, sale.Lines.Count);
        sale.SetLineNote(sale.Lines[2].Id, "sin hielo", Now);
        sale.AddLine(Spec(variant), 1m, Now);
        Assert.Equal(4, sale.Lines.Count);
    }

    [Theory]
    [InlineData("0", SellBy.Unit)]
    [InlineData("-1", SellBy.Unit)]
    [InlineData("1.5", SellBy.Unit)]
    [InlineData("100000", SellBy.Unit)]
    [InlineData("99999.001", SellBy.Weight)]
    [InlineData("0.0001", SellBy.Weight)]
    public void AddLine_WithInvalidQuantity_ReturnsInvalidQuantity(string quantity, SellBy sellBy)
    {
        var sale = NewSale();
        var result = sale.AddLine(Spec(sellBy: sellBy), decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), Now);
        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.InvalidQuantity, result.Error.Code);
        Assert.Empty(sale.Lines);
    }

    [Theory]
    [InlineData("1", SellBy.Unit)]
    [InlineData("99999", SellBy.Unit)]
    [InlineData("0.001", SellBy.Weight)]
    [InlineData("2.355", SellBy.Weight)]
    [InlineData("99999", SellBy.Weight)]
    public void AddLine_WithValidQuantity_Succeeds(string quantity, SellBy sellBy) 
    {
        Assert.True(NewSale().AddLine(Spec(sellBy: sellBy), decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), Now).IsSuccess);
    }

    [Fact]
    public void AddLine_MergingAboveMaximumQuantity_ReturnsInvalidQuantity()
    {
        var sale = NewSale();
        var variant = Guid.NewGuid();
        Assert.True(sale.AddLine(Spec(variant), 99_999m, Now).IsSuccess);
        Assert.Equal(ErrorCodes.InvalidQuantity, sale.AddLine(Spec(variant), 1m, Now).Error.Code);
        Assert.Equal(99_999m, sale.Lines[0].Quantity);
    }

    [Fact]
    public void AddLine_Beyond500Lines_ReturnsLineLimitExceeded()
    {
        var sale = NewSale();
        for (var i = 0; i < 500; i++)
        {
            Assert.True(sale.AddLine(Spec(Guid.NewGuid()), 1m, Now).IsSuccess);
        }

        Assert.Equal(ErrorCodes.LineLimitExceeded, sale.AddLine(Spec(Guid.NewGuid()), 1m, Now).Error.Code);
        Assert.Equal(500, sale.Lines.Count);

        Assert.True(// A merge needs no new line, so it still works at the limit.
        sale.AddLine(Spec(sale.Lines[0].VariantId), 1m, Now).IsSuccess);
    }

    [Fact]
    public void ChangeQuantity_ToZero_RemovesLineAndUpdatesTotals()
    {
        var sale = NewSale();
        var line = sale.AddLine(Spec(taxes: Iva19), 2m, Now).Value;
        Assert.Equal(2380m, sale.Total);

        Assert.True(sale.ChangeQuantity(line.Id, 3m, Now).IsSuccess);
        Assert.Equal(3570m, sale.Total);
        Assert.True(sale.ChangeQuantity(line.Id, 0m, Now).IsSuccess);
        Assert.Empty(sale.Lines);
        Assert.Equal(0m, sale.Total);
        Assert.Equal(0m, sale.TaxTotal);
    }

    [Fact]
    public void OverrideUnitPrice_OnDraft_RecomputesTotalsAndStampsActivity()
    {
        var sale = NewSale(included: true);
        var line = sale.AddLine(Spec(price: 11900m, taxes: Iva19), 1m, Now).Value;
        Assert.Equal(10000m, sale.Subtotal);
        Assert.Equal(1900m, sale.TaxTotal);
        Assert.Equal(11900m, sale.Total);
        Assert.Equal(1900m, line.Taxes.Single().Amount);

        var later = Now.AddMinutes(5);
        Assert.True(sale.OverrideUnitPrice(line.Id, 5950m, later).IsSuccess);
        Assert.Equal(5950m, sale.Total);
        Assert.True(line.UnitPriceOverridden);
        Assert.Equal(later, sale.LastActivityAt);
        Assert.Equal(950m, sale.TaxBreakdown.Single().TaxAmount);
    }

    [Fact]
    public void SetLineDiscount_WithInvalidRangeOrNoDiscountProduct_ReturnsError()
    {
        var sale = NewSale();
        var line = sale.AddLine(Spec(price: 10000m), 1m, Now).Value;
        var blocked = sale.AddLine(Spec(price: 4000m, noDiscount: true), 1m, Now).Value;

        Assert.Equal(ErrorCodes.ValidationFailed, sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Percent, 0m), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Percent, 100.01m), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Percent, 10.555m), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.DiscountExceedsAmount, sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Amount, 10001m), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.ProductNotDiscountable, sale.SetLineDiscount(blocked.Id, new DiscountInput(DiscountKind.Percent, 10m), null, Now).Error.Code);

        Assert.True(sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now).IsSuccess);
        Assert.Equal(9000m, line.NetAmount);
        Assert.True(sale.SetLineDiscount(line.Id, new DiscountInput(DiscountKind.Amount, 10000m), "PROMOTION", Now).IsSuccess);
        Assert.Equal(0m, line.NetAmount);
        Assert.True(sale.ClearLineDiscount(line.Id, Now).IsSuccess);
        Assert.Equal(10000m, line.NetAmount);
    }

    [Fact]
    public void SetDocumentDiscount_OverSeveralLines_ProratesAndFollowsLines()
    {
        var sale = NewSale();
        var a = sale.AddLine(Spec(price: 6000m), 1m, Now).Value;
        var b = sale.AddLine(Spec(price: 4000m), 1m, Now).Value;
        sale.AddLine(Spec(price: 500m, noDiscount: true), 1m, Now);

        Assert.True(sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, 1000m), "PROMOTION", Now).IsSuccess);
        Assert.Equal(600m, a.DocumentDiscountShare);
        Assert.Equal(400m, b.DocumentDiscountShare);
        Assert.Equal(1000m, sale.DocDiscountAmount);
        Assert.Equal(9500m, sale.Total);

        sale.ChangeQuantity(b.Id, 0m, Now);
        Assert.Equal(1000m, a.DocumentDiscountShare);

        Assert.Equal(ErrorCodes.DiscountExceedsAmount, sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, 6001m), null, Now).Error.Code);
        Assert.True(sale.ClearDocumentDiscount(Now).IsSuccess);
        Assert.False(sale.HasDocumentDiscount);
        Assert.Equal(6500m, sale.Total);
    }

    [Fact]
    public void SetDocumentDiscount_WithoutDiscountableLine_ReturnsProductNotDiscountable()
    {
        var sale = NewSale();
        sale.AddLine(Spec(price: 4000m, noDiscount: true), 1m, Now);
        Assert.Equal(ErrorCodes.ProductNotDiscountable, sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 10m), null, Now).Error.Code);
    }

    [Fact]
    public void Mutate_OnDiscardedSale_ReturnsSaleNotEditable()
    {
        var sale = NewSale();
        var line = sale.AddLine(Spec(), 1m, Now).Value;
        Assert.True(sale.Discard(Now).IsSuccess);
        Assert.Equal(SaleStatus.Discarded, sale.Status);

        Assert.Equal(ErrorCodes.SaleNotEditable, sale.AddLine(Spec(), 1m, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.ChangeQuantity(line.Id, 2m, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.RemoveLine(line.Id, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.SetCustomer(Guid.NewGuid(), Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 1m), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Discard(Now).Error.Code);
    }

    [Fact]
    public void ChangeQuantity_WithUnknownLine_ReturnsNotFound()
    {
        var sale = NewSale();
        Assert.Equal(ErrorCodes.NotFound, sale.ChangeQuantity(Guid.NewGuid(), 1m, Now).Error.Code);
        Assert.Equal(ErrorCodes.NotFound, sale.RemoveLine(Guid.NewGuid(), Now).Error.Code);
    }

    [Fact]
    public void Complete_WithoutLinesOrTicket_FailsAndWithBothClosesSale()
    {
        var sale = NewSale();
        Assert.Equal(ErrorCodes.EmptySale, sale.Complete("A-00000001", 0m, 0m, 0m, Now).Error.Code);

        sale.AddLine(Spec(), 1m, Now);
        Assert.True(sale.Complete(" ", 0m, 1000m, 0m, Now).IsFailure);
        Assert.True(sale.Complete("A-00000001", 0m, 1000m, 0m, Now.AddMinutes(1)).IsSuccess);

        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal("A-00000001", sale.TicketNumber);
        Assert.Equal(Now.AddMinutes(1), sale.CompletedAt);
        Assert.Equal(1000m, sale.PaidTotal);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Complete("A-00000002", 0m, 1000m, 0m, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Discard(Now).Error.Code);
    }

    [Fact]
    public void Void_OnCompletedSale_VoidsAndKeepsTicket()
    {
        var sale = NewSale();
        sale.AddLine(Spec(), 1m, Now);
        Assert.Equal(ErrorCodes.SaleNotVoidable, sale.Void("ERROR", null, Guid.NewGuid(), null, Now).Error.Code);

        sale.Complete("A-00000007", 0m, 1000m, 0m, Now);
        Assert.Equal(ErrorCodes.VoidReasonRequired, sale.Void(" ", null, Guid.NewGuid(), null, Now).Error.Code);
        var supervisor = Guid.NewGuid();
        Assert.True(sale.Void("error", "digitacion", Guid.NewGuid(), supervisor, Now.AddHours(1)).IsSuccess);

        Assert.Equal(SaleStatus.Voided, sale.Status);
        Assert.Equal("A-00000007", sale.TicketNumber);
        Assert.Equal("ERROR", sale.VoidReason);
        Assert.Equal(supervisor, sale.AuthorizedBy);
        Assert.Equal(ErrorCodes.SaleNotVoidable, sale.Void("ERROR", null, Guid.NewGuid(), null, Now).Error.Code);
    }

    [Fact]
    public void Reprice_WithNewTaxProfiles_AppliesThemAtIssueInstant()
    {
        var sale = NewSale();
        var variant = Guid.NewGuid();
        sale.AddLine(Spec(variant, price: 1000m, taxes: Iva19), 1m, Now);
        Assert.Equal(1190m, sale.Total);

        var iva20 = Iva19 with { Name = "IVA 20%", Rate = 20m };
        var issued = Now.AddDays(30);
        Assert.True(sale.Reprice(new Dictionary<Guid, TaxProfileSnapshot> { [variant] = new TaxProfileSnapshot(Guid.NewGuid(), "IVA", "DEFAULT", [iva20]) }, issued, issued).IsSuccess);

        Assert.Equal(1200m, sale.Total);
        Assert.Equal(issued, sale.IssuedAt);
        Assert.Equal("IVA 20%", sale.Lines[0].Taxes.Single().Name);
    }

    [Fact]
    public void CanTransition_AllStatusPairs_MatchesSpecStateTable()
    {
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Draft, SaleStatus.Completed));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Draft, SaleStatus.Discarded));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Completed, SaleStatus.Voided));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Completed, SaleStatus.VoidPendingFiscal));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.VoidPendingFiscal, SaleStatus.Voided));

        // POS-02, POS-05 and PAG-03 transitions: PARTIALLY_PAID is reachable from DRAFT only.
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Draft, SaleStatus.Parked));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Parked, SaleStatus.Draft));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Parked, SaleStatus.Discarded));
        Assert.True(SaleStatusRules.CanTransition(SaleStatus.Draft, SaleStatus.Split));
        foreach (var status in Enum.GetValues<SaleStatus>())
        {
            Assert.Equal(status == SaleStatus.Draft, SaleStatusRules.CanTransition(status, SaleStatus.PartiallyPaid));
            Assert.False(SaleStatusRules.CanTransition(SaleStatus.Split, status));
            Assert.False(SaleStatusRules.CanTransition(status, SaleStatus.Draft) && status != SaleStatus.Parked);
            Assert.False(SaleStatusRules.CanTransition(status, SaleStatus.Parked) && status != SaleStatus.Draft);
            Assert.False(SaleStatusRules.CanTransition(status, SaleStatus.Split) && status != SaleStatus.Draft);
        }

        Assert.False(SaleStatusRules.CanTransition(SaleStatus.Parked, SaleStatus.Completed));
        Assert.False(SaleStatusRules.CanTransition(SaleStatus.Parked, SaleStatus.Split));
        Assert.Equal(new[] { SaleStatus.Draft, SaleStatus.Parked }, Enum.GetValues<SaleStatus>().Where(SaleStatusRules.IsPurgeable));
        Assert.True(SaleStatusRules.BlocksSessionClosing(SaleStatus.Parked));
        Assert.False(SaleStatusRules.BlocksSessionClosing(SaleStatus.Split));

        Assert.False(SaleStatusRules.CanTransition(SaleStatus.Discarded, SaleStatus.Completed));
        Assert.False(SaleStatusRules.CanTransition(SaleStatus.Voided, SaleStatus.Completed));
        Assert.True(SaleStatusRules.IsEditable(SaleStatus.Draft));
        Assert.Equal(new[] { SaleStatus.Draft }, Enum.GetValues<SaleStatus>().Where(SaleStatusRules.IsEditable));
        Assert.True(SaleStatusRules.BlocksSessionClosing(SaleStatus.Draft));
        Assert.False(SaleStatusRules.BlocksSessionClosing(SaleStatus.Completed));
    }
}
