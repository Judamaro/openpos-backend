// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>CLI-03: the validity reasons of a coupon, its fields, the discount sources of a sale (one document discount per sale) and that proration is unaffected.</summary>
public sealed class CouponAndLoyaltyDiscountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static Sale NewSale(Guid? customerId = null, bool noDiscountLine = false)
    {
        var sale = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), customerId ?? Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        Assert.True(sale.AddLine(Spec("A", 6000m), 1m, Now).IsSuccess);
        Assert.True(sale.AddLine(Spec("B", 4000m), 1m, Now).IsSuccess);
        if (noDiscountLine)
        {
            Assert.True(sale.AddLine(Spec("C", 1000m, noDiscount: true), 1m, Now).IsSuccess);
        }

        return sale;
    }

    private static LineSpec Spec(string name, decimal price, bool noDiscount = false) =>
        new(Guid.NewGuid(), name, name, price, false, SellBy.Unit, null, noDiscount, TaxProfileSnapshot.None);

    private static Coupon NewCoupon(CouponType type = CouponType.Percent, decimal value = 10m, decimal? min = null, DateTimeOffset? from = null, DateTimeOffset? to = null, int? maxUses = null, int? perCustomer = null, string code = "PROMO-10") =>
        Coupon.Create(null, new CouponDraft(code, type, value, min, from ?? Now.AddDays(-1), to, maxUses, perCustomer)).Value;

    // ----- validity reasons ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Check_AValidCoupon_HasNoReason() =>
        Assert.Null(CouponRules.Check(NewCoupon(min: 5000m, maxUses: 3, perCustomer: 1), Now, 10000m, true, 2, 0));

    [Fact]
    public void Check_ReportsTheReasonOfEachRule()
    {
        var archived = NewCoupon();
        archived.Update(new CouponPatch(Status: CouponStatus.Archived));

        Assert.Equal(CouponInvalidReason.Inactive, CouponRules.Check(archived, Now, 10000m, true, 0, 0));
        Assert.Equal(CouponInvalidReason.NotStarted, CouponRules.Check(NewCoupon(from: Now.AddHours(1)), Now, 10000m, true, 0, 0));
        Assert.Equal(CouponInvalidReason.Expired, CouponRules.Check(NewCoupon(to: Now.AddSeconds(-1)), Now, 10000m, true, 0, 0));
        Assert.Equal(CouponInvalidReason.MinPurchase, CouponRules.Check(NewCoupon(min: 10000.01m), Now, 10000m, true, 0, 0));
        Assert.Equal(CouponInvalidReason.Exhausted, CouponRules.Check(NewCoupon(maxUses: 5), Now, 10000m, true, 5, 0));
        Assert.Equal(CouponInvalidReason.CustomerRequired, CouponRules.Check(NewCoupon(perCustomer: 1), Now, 10000m, false, 0, 0));
        Assert.Equal(CouponInvalidReason.CustomerExhausted, CouponRules.Check(NewCoupon(perCustomer: 2), Now, 10000m, true, 7, 2));
    }

    [Fact]
    public void Check_TheMinimumAndTheExpiryAreInclusive()
    {
        Assert.Null(CouponRules.Check(NewCoupon(min: 10000m, to: Now), Now, 10000m, true, 0, 0));
        Assert.Equal(CouponInvalidReason.NotStarted, CouponRules.Check(NewCoupon(from: Now.AddTicks(1)), Now, 10000m, true, 0, 0));
        Assert.Null(CouponRules.Check(NewCoupon(from: Now), Now, 10000m, true, 0, 0));
    }

    [Fact]
    public void Check_WhenSeveralRulesFail_TheFirstOneInOrderWins()
    {
        var coupon = NewCoupon(min: 99999m, from: Now.AddDays(-10), to: Now.AddDays(-1), maxUses: 1);
        Assert.Equal(CouponInvalidReason.Expired, CouponRules.Check(coupon, Now, 1m, true, 1, 0));
    }

    [Theory]
    [InlineData(CouponInvalidReason.NotFound, "NOT_FOUND")]
    [InlineData(CouponInvalidReason.Inactive, "INACTIVE")]
    [InlineData(CouponInvalidReason.NotStarted, "NOT_STARTED")]
    [InlineData(CouponInvalidReason.Expired, "EXPIRED")]
    [InlineData(CouponInvalidReason.MinPurchase, "MIN_PURCHASE")]
    [InlineData(CouponInvalidReason.Exhausted, "EXHAUSTED")]
    [InlineData(CouponInvalidReason.CustomerRequired, "CUSTOMER_REQUIRED")]
    [InlineData(CouponInvalidReason.CustomerExhausted, "CUSTOMER_EXHAUSTED")]
    public void CouponInvalid_CarriesTheReasonAsAnExtension(CouponInvalidReason reason, string name)
    {
        var error = SaleErrors.CouponInvalid(reason);

        Assert.Equal(ErrorCodes.CouponInvalid, error.Code);
        Assert.Equal(name, error.Extensions!["reason"]);
        Assert.Equal(name, CouponRules.ReasonName(reason));
    }

    // ----- the fields ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("promo-10", true)]
    [InlineData("  abcd ", true)]
    [InlineData("ABC", false)]
    [InlineData("PROMO_10", false)]
    [InlineData("PROMO 10", false)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ-0123456789", false)]
    public void Create_ValidatesTheCodeAndStoresItInUpperCase(string code, bool valid)
    {
        var result = Coupon.Create(null, new CouponDraft(code, CouponType.Percent, 10m, null, Now, null, null, null));

        Assert.Equal(valid, result.IsSuccess);
        if (valid)
        {
            Assert.Equal(code.Trim().ToUpperInvariant(), result.Value.Code);
        }
    }

    [Theory]
    [InlineData(CouponType.Percent, 0, false)]
    [InlineData(CouponType.Percent, 100, true)]
    [InlineData(CouponType.Percent, 100.01, false)]
    [InlineData(CouponType.Percent, 12.345, false)]
    [InlineData(CouponType.Amount, 0, false)]
    [InlineData(CouponType.Amount, 5000.5, true)]
    [InlineData(CouponType.Amount, 5000.12345, false)]
    public void Create_ValidatesTheValueOfTheType(CouponType type, double value, bool valid) =>
        Assert.Equal(valid, Coupon.Create(null, new CouponDraft("PROMO", type, (decimal)value, null, Now, null, null, null)).IsSuccess);

    [Fact]
    public void Create_RejectsAnExpiryBeforeTheStartAndLimitsBelowOne()
    {
        Assert.False(Coupon.Create(null, new CouponDraft("PROMO", CouponType.Percent, 10m, null, Now, Now, null, null)).IsSuccess);
        Assert.False(Coupon.Create(null, new CouponDraft("PROMO", CouponType.Percent, 10m, null, Now, null, 0, null)).IsSuccess);
        Assert.False(Coupon.Create(null, new CouponDraft("PROMO", CouponType.Percent, 10m, null, Now, null, null, 0)).IsSuccess);
        Assert.False(Coupon.Create(null, new CouponDraft("PROMO", CouponType.Percent, 10m, -1m, Now, null, null, null)).IsSuccess);
    }

    [Fact]
    public void Update_ReportsWhatChangedAndClearsWithAnExplicitNull()
    {
        var coupon = NewCoupon(min: 5000m, maxUses: 10);

        var changed = coupon.Update(new CouponPatch(Value: 15m, MinPurchase: Patchable<decimal?>.Of(null), MaxUses: Patchable<int?>.Of(null), Status: CouponStatus.Archived));

        Assert.True(changed.IsSuccess);
        Assert.Equal(["value", "min_purchase", "max_uses", "status"], changed.Value);
        Assert.Null(coupon.MinPurchase);
        Assert.Null(coupon.MaxUses);
        Assert.Equal(15m, coupon.Value);
        Assert.Empty(coupon.Update(new CouponPatch()).Value);
    }

    [Fact]
    public void Update_WithAnInvalidValue_ChangesNothing()
    {
        var coupon = NewCoupon();

        var result = coupon.Update(new CouponPatch(Code: "ok-code", Value: 101m));

        Assert.True(result.IsFailure);
        Assert.Equal("PROMO-10", coupon.Code);
        Assert.Equal(10m, coupon.Value);
    }

    [Fact]
    public void DiscountFor_KeepsTheValueOfTheCouponAndTheEngineCapsTheAmount()
    {
        Assert.Equal(new DiscountInput(DiscountKind.Percent, 10m), CouponRules.DiscountFor(NewCoupon()));
        Assert.Equal(new DiscountInput(DiscountKind.Amount, 5000m), CouponRules.DiscountFor(NewCoupon(CouponType.Amount, 5000m)));
    }

    [Fact]
    public void AnAmountCoupon_AboveTheCart_GrowsWithTheCartUpToItsValue()
    {
        var sale = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        Assert.True(sale.AddLine(Spec("A", 5000m), 1m, Now).IsSuccess);
        Assert.True(sale.SetCouponDiscount(NewCoupon(CouponType.Amount, 10000m), Now).IsSuccess);
        Assert.Equal(5000m, sale.DocDiscountAmount);

        Assert.True(sale.AddLine(Spec("B", 3000m), 1m, Now).IsSuccess);
        Assert.Equal(8000m, sale.DocDiscountAmount);

        Assert.True(sale.AddLine(Spec("C", 4000m), 1m, Now).IsSuccess);
        Assert.Equal(10000m, sale.DocDiscountAmount);
        Assert.Equal(2000m, sale.Total);
    }

    // ----- one document discount per sale -------------------------------------------------------------------------------------------

    [Fact]
    public void ADocumentDiscount_OfAnotherSourceIsRejectedWithDocumentDiscountTaken()
    {
        var manual = NewSale();
        Assert.True(manual.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 5m), "PROMOTION", Now).IsSuccess);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, manual.SetCouponDiscount(NewCoupon(), Now).Error.Code);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, manual.SetLoyaltyDiscount(10, 100m, Now).Error.Code);

        var coupon = NewSale();
        Assert.True(coupon.SetCouponDiscount(NewCoupon(), Now).IsSuccess);
        Assert.Equal(DocDiscountSource.Coupon, coupon.DocDiscountSource);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, coupon.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 5m), "PROMOTION", Now).Error.Code);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, coupon.SetLoyaltyDiscount(10, 100m, Now).Error.Code);

        var loyalty = NewSale();
        Assert.True(loyalty.SetLoyaltyDiscount(10, 100m, Now).IsSuccess);
        Assert.Equal(DocDiscountSource.Loyalty, loyalty.DocDiscountSource);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, loyalty.SetCouponDiscount(NewCoupon(), Now).Error.Code);
        Assert.Equal(ErrorCodes.DocumentDiscountTaken, loyalty.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 5m), "PROMOTION", Now).Error.Code);
    }

    [Fact]
    public void ADocumentDiscount_OfTheSameSourceReplacesTheOldOne()
    {
        var sale = NewSale();
        Assert.True(sale.SetLoyaltyDiscount(10, 100m, Now).IsSuccess);
        Assert.True(sale.SetLoyaltyDiscount(20, 200m, Now).IsSuccess);
        Assert.Equal(200m, sale.DocDiscountAmount);
        Assert.Equal(20, sale.DocDiscountPoints);

        var other = NewSale();
        Assert.True(other.SetCouponDiscount(NewCoupon(code: "UNO-1"), Now).IsSuccess);
        Assert.True(other.SetCouponDiscount(NewCoupon(CouponType.Amount, 500m, code: "DOS-2"), Now).IsSuccess);
        Assert.Equal("DOS-2", other.DocDiscountCouponCode);
        Assert.Equal(500m, other.DocDiscountAmount);
    }

    [Fact]
    public void RemovingTheDiscount_FreesTheSlotAndClearsTheSourceData()
    {
        var sale = NewSale();
        var coupon = NewCoupon();
        Assert.True(sale.SetCouponDiscount(coupon, Now).IsSuccess);
        Assert.Equal(coupon.Id, sale.DocDiscountCouponId);

        Assert.Equal(ErrorCodes.NotFound, sale.ClearDocumentDiscountOf(DocDiscountSource.Loyalty, Now).Error.Code);
        Assert.True(sale.ClearDocumentDiscountOf(DocDiscountSource.Coupon, Now).IsSuccess);

        Assert.False(sale.HasDocumentDiscount);
        Assert.Null(sale.DocDiscountCouponId);
        Assert.Null(sale.DocDiscountCouponCode);
        Assert.Equal(DocDiscountSource.Manual, sale.DocDiscountSource);
        Assert.True(sale.SetLoyaltyDiscount(5, 50m, Now).IsSuccess);
    }

    [Fact]
    public void LineDiscounts_CombineWithAnyDocumentDiscountSource()
    {
        var sale = NewSale();
        Assert.True(sale.SetLoyaltyDiscount(10, 100m, Now).IsSuccess);
        Assert.True(sale.SetLineDiscount(sale.Lines[0].Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now).IsSuccess);

        Assert.Equal(600m + 100m, sale.DiscountTotal);
    }

    [Fact]
    public void LoyaltyAndCoupon_RespectNoDiscountLines()
    {
        var sale = NewSale(noDiscountLine: true);

        Assert.Equal(10000m, sale.DiscountableBase);
        Assert.Equal(11000m, sale.PurchaseAmount);
        Assert.Equal(ErrorCodes.DiscountExceedsAmount, sale.SetLoyaltyDiscount(1100, 11000m, Now).Error.Code);
        Assert.True(sale.SetCouponDiscount(NewCoupon(CouponType.Amount, 50000m), Now).IsSuccess);
        Assert.Equal(10000m, sale.DocDiscountAmount);
        Assert.Equal(1000m, sale.Total);

        var onlyNoDiscount = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        onlyNoDiscount.AddLine(Spec("X", 1000m, noDiscount: true), 1m, Now);
        Assert.Equal(ErrorCodes.ProductNotDiscountable, onlyNoDiscount.SetCouponDiscount(NewCoupon(), Now).Error.Code);
        Assert.Equal(ErrorCodes.ProductNotDiscountable, onlyNoDiscount.SetLoyaltyDiscount(1, 10m, Now).Error.Code);
    }

    [Fact]
    public void TheProrationOfTheDiscount_IsTheSameWhateverTheSource()
    {
        var manual = NewSale();
        var loyalty = NewSale();
        var coupon = NewSale();
        Assert.True(manual.SetDocumentDiscount(new DiscountInput(DiscountKind.Amount, 1000m), "PROMOTION", Now).IsSuccess);
        Assert.True(loyalty.SetLoyaltyDiscount(100, 1000m, Now).IsSuccess);
        Assert.True(coupon.SetCouponDiscount(NewCoupon(CouponType.Amount, 1000m), Now).IsSuccess);

        foreach (var sale in new[] { loyalty, coupon })
        {
            Assert.Equal(manual.Lines.Select(line => line.DocumentDiscountShare), sale.Lines.Select(line => line.DocumentDiscountShare));
            Assert.Equal(manual.Total, sale.Total);
            Assert.Equal(1000m, sale.DocDiscountAmount);
        }

        Assert.Equal([600m, 400m], manual.Lines.Select(line => line.DocumentDiscountShare));
    }

    [Fact]
    public void ACouponPercent_FollowsTheLinesLikeAManualOne()
    {
        var sale = NewSale();
        Assert.True(sale.SetCouponDiscount(NewCoupon(value: 10m), Now).IsSuccess);
        Assert.Equal(1000m, sale.DocDiscountAmount);

        sale.RemoveLine(sale.Lines[1].Id, Now);
        Assert.Equal(600m, sale.DocDiscountAmount);
    }

    [Fact]
    public void ChangingTheCustomer_DropsALoyaltyDiscountButKeepsTheOthers()
    {
        var loyalty = NewSale();
        loyalty.SetLoyaltyDiscount(10, 100m, Now);
        Assert.True(loyalty.SetCustomer(Guid.NewGuid(), Now).IsSuccess);
        Assert.False(loyalty.HasDocumentDiscount);
        Assert.Equal(10000m, loyalty.Total);

        var coupon = NewSale();
        coupon.SetCouponDiscount(NewCoupon(), Now);
        coupon.SetCustomer(Guid.NewGuid(), Now);
        Assert.True(coupon.HasDocumentDiscount);

        var same = NewSale();
        same.SetLoyaltyDiscount(10, 100m, Now);
        same.SetCustomer(same.CustomerId, Now);
        Assert.True(same.HasDocumentDiscount);
    }

    [Fact]
    public void EffectiveLoyaltyPoints_AreReducedWhenTheCartShrinksAndRoundedUp()
    {
        var sale = NewSale();
        Assert.True(sale.SetLoyaltyDiscount(1000, 9000m, Now).IsSuccess);
        Assert.Equal(1000, sale.EffectiveLoyaltyPoints());

        // The engine can only discount what is left: 6000 of the 9000 asked for.
        sale.RemoveLine(sale.Lines[1].Id, Now);
        Assert.Equal(6000m, sale.DocDiscountAmount);
        Assert.Equal((int)decimal.Ceiling(1000m * sale.DocDiscountAmount / 9000m), sale.EffectiveLoyaltyPoints());

        Assert.Equal(0, NewSale().EffectiveLoyaltyPoints());
    }

    [Fact]
    public void ADocumentDiscount_OfAnEmptyCartIsDropped()
    {
        var sale = NewSale();
        sale.SetCouponDiscount(NewCoupon(), Now);
        foreach (var line in sale.Lines.ToList())
        {
            sale.RemoveLine(line.Id, Now);
        }

        Assert.False(sale.HasDocumentDiscount);
        Assert.Null(sale.DocDiscountCouponId);
        Assert.Equal(DocDiscountSource.Manual, sale.DocDiscountSource);
    }

    [Fact]
    public void Split_CarriesAManualDiscountButNotALoyaltyOrCouponOne()
    {
        var manual = NewSale();
        manual.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now);
        var coupon = NewSale();
        coupon.SetCouponDiscount(NewCoupon(), Now);

        var manualChildren = manual.Split([new SplitPart([new SplitLineQuantity(manual.Lines[0].Id, 1m)]), new SplitPart([new SplitLineQuantity(manual.Lines[1].Id, 1m)])], Guid.NewGuid(), Now).Value;
        var couponChildren = coupon.Split([new SplitPart([new SplitLineQuantity(coupon.Lines[0].Id, 1m)]), new SplitPart([new SplitLineQuantity(coupon.Lines[1].Id, 1m)])], Guid.NewGuid(), Now).Value;

        Assert.All(manualChildren, child => Assert.Equal(DocDiscountSource.Manual, child.DocDiscountSource));
        Assert.All(manualChildren, child => Assert.True(child.HasDocumentDiscount));
        Assert.All(couponChildren, child => Assert.False(child.HasDocumentDiscount));
        Assert.Equal(10000m, couponChildren.Sum(child => child.Total));
    }
}
