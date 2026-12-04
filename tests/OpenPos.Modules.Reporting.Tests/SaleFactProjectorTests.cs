// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class SaleFactProjectorTests
{
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid Register = Guid.NewGuid();
    private static readonly Guid Cashier = Guid.NewGuid();
    private static readonly Guid Coffee = Guid.NewGuid();
    private static readonly Guid Tea = Guid.NewGuid();
    private static readonly Guid Cup = Guid.NewGuid();
    private static readonly Guid Drinks = Guid.NewGuid();
    private static readonly Guid Cash = Guid.NewGuid();
    private static readonly Guid Card = Guid.NewGuid();
    private static readonly BusinessCalendar Bogota = BusinessCalendar.For("America/Bogota");

    private static SaleCompletedLine Line(int number, Guid variant, decimal quantity, decimal net, decimal tax, decimal discount = 0m, decimal share = 0m, decimal? cost = null) =>
        new(Guid.NewGuid(), number, variant, "SKU", "Name", quantity, net / quantity, cost, net + discount + share, discount, share, net, tax, net + tax, []);

    private static SaleCompletedPayment Payment(Guid method, string name, decimal amount, string status = "CAPTURED") =>
        new(Guid.NewGuid(), method, name.ToUpperInvariant(), name, "CASH", amount, null, 0m, null, status);

    private static SaleFactRecord Sale(DateTimeOffset completedAt, IReadOnlyList<SaleCompletedLine> lines, IReadOnlyList<SaleCompletedPayment> payments, DateTimeOffset? voidedAt = null) =>
        new(Guid.NewGuid(), "A-1", Branch, Register, Cashier, Guid.NewGuid(), "COP", completedAt, voidedAt, lines, payments);

    private static readonly IReadOnlyDictionary<Guid, Guid?> Categories = new Dictionary<Guid, Guid?> { [Coffee] = Drinks, [Tea] = Drinks, [Cup] = null };

    [Fact]
    public void Project_WithTwoVariantsOfTheSameCategory_CountsTheTicketOncePerGrouping()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 2, 10000m, 1900m), Line(2, Tea, 1, 5000m, 950m), Line(3, Cup, 1, 3000m, 570m)], [Payment(Cash, "Efectivo", 21420m)]);

        var facts = SaleFactProjector.Project(sale, Bogota, Categories);

        Assert.Equal(3, facts.Sales.Count);
        Assert.Equal(1, facts.Sales.Sum(row => row.SalesCount));
        Assert.Equal(2, facts.Sales.Sum(row => row.CategorySalesCount));
        Assert.Equal(3, facts.Sales.Sum(row => row.VariantSalesCount));
        Assert.Equal(1, facts.Sales[0].SalesCount);
    }

    [Fact]
    public void Project_WithModifierSubLines_AddsMoneyAndCostToTheParentRowWithoutUnitsOrCounts()
    {
        var parent = Line(1, Coffee, 2, 36000m, 0m, cost: 1000m);
        var extra = Line(2, Coffee, 2, 4000m, 0m, cost: 500m) with { IsModifier = true, ParentLineNo = 1 };
        var free = Line(3, Coffee, 2, 1m, 0m) with { IsModifier = true, ParentLineNo = 1, UnitPrice = 0m, NetAmount = 0m, GrossAmount = 0m, Total = 0m };
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [parent, extra, free], [Payment(Cash, "Efectivo", 40000m)]);

        var facts = SaleFactProjector.Project(sale, Bogota, Categories);

        var row = Assert.Single(facts.Sales);
        Assert.Equal(2m, row.Units);
        Assert.Equal(40000m, row.Net);
        Assert.Equal(40000m, row.Total);
        Assert.Equal(2000m + 1000m, row.Cost);
        Assert.Equal(1, row.SalesCount);
        Assert.Equal(1, row.VariantSalesCount);
        Assert.Equal(1, row.CategorySalesCount);
    }

    [Fact]
    public void Project_WithUncategorizedVariant_UsesTheSentinelCategory()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Cup, 1, 3000m, 570m)], [Payment(Cash, "Efectivo", 3570m)]);

        var facts = SaleFactProjector.Project(sale, Bogota, Categories);

        Assert.Equal(FactKeys.NoCategory, facts.Sales[0].CategoryId);
    }

    [Fact]
    public void Project_AddsDocumentDiscountShareToDiscountsAndComputesCost()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 4, 10000m, 1900m, discount: 500m, share: 250m, cost: 1250.5m)], [Payment(Cash, "Efectivo", 11900m)]);

        var row = SaleFactProjector.Project(sale, Bogota, Categories).Sales[0];

        Assert.Equal(750m, row.Discounts);
        Assert.Equal(5002m, row.Cost);
        Assert.Equal(11900m, row.Total);
        Assert.Equal(4m, row.Units);
    }

    [Fact]
    public void Project_WithTheSameVariantTwice_MergesTheLinesIntoOneRow()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 1, 4000m, 760m), Line(2, Coffee, 2, 8000m, 1520m)], [Payment(Cash, "Efectivo", 14280m)]);

        var facts = SaleFactProjector.Project(sale, Bogota, Categories);

        Assert.Single(facts.Sales);
        Assert.Equal(3m, facts.Sales[0].Units);
        Assert.Equal(12000m, facts.Sales[0].Net);
        Assert.Equal(1, facts.Sales[0].VariantSalesCount);
    }

    [Fact]
    public void Project_AssignsTheSaleToTheBusinessDayAcrossMidnight()
    {
        var late = Sale(new DateTimeOffset(2026, 3, 10, 4, 59, 59, TimeSpan.Zero), [Line(1, Coffee, 1, 1000m, 0m)], []);
        var early = Sale(new DateTimeOffset(2026, 3, 10, 5, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 1, 1000m, 0m)], []);

        Assert.Equal(new DateOnly(2026, 3, 9), SaleFactProjector.Project(late, Bogota, Categories).Sales[0].Date);
        Assert.Equal(new DateOnly(2026, 3, 10), SaleFactProjector.Project(early, Bogota, Categories).Sales[0].Date);
    }

    [Fact]
    public void Project_GroupsPaymentsByMethod()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 1, 1000m, 0m)], [Payment(Cash, "Efectivo", 400m), Payment(Cash, "Efectivo", 100m), Payment(Card, "Tarjeta", 500m)]);

        var payments = SaleFactProjector.Project(sale, Bogota, Categories).Payments;

        Assert.Equal(2, payments.Count);
        Assert.Equal(500m, payments.Single(row => row.MethodId == Cash).Amount);
        Assert.Equal(2, payments.Single(row => row.MethodId == Cash).Count);
    }

    [Fact]
    public void Project_IgnoresPaymentsThatNeverCollected()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 1, 1000m, 0m)], [Payment(Cash, "Efectivo", 400m, "FAILED"), Payment(Card, "Tarjeta", 600m, "REFUNDED")]);

        var payments = SaleFactProjector.Project(sale, Bogota, Categories).Payments;

        Assert.Single(payments);
        Assert.Equal(Card, payments[0].MethodId);
    }

    [Fact]
    public void ToVoid_KeepsTheSaleDayAndUsesTheVoidDay()
    {
        var sale = Sale(new DateTimeOffset(2026, 3, 9, 15, 0, 0, TimeSpan.Zero), [Line(1, Coffee, 1, 1000m, 0m)], [Payment(Cash, "Efectivo", 1000m)]);
        var facts = SaleFactProjector.Project(sale, Bogota, Categories);

        var (sales, payments) = SaleFactProjector.ToVoid(facts, new DateOnly(2026, 3, 10));

        Assert.Equal(new DateOnly(2026, 3, 9), sales[0].SaleDate);
        Assert.Equal(new DateOnly(2026, 3, 10), sales[0].VoidDate);
        Assert.Equal(1000m, sales[0].Net);
        Assert.Equal(new DateOnly(2026, 3, 10), payments[0].VoidDate);
    }

    [Fact]
    public void SameFigures_WithDifferentTotals_IsFalse()
    {
        var first = new SalesDailyFact { Net = 10m, Total = 12m };
        var second = new SalesDailyFact { Net = 10m, Total = 13m };

        Assert.False(first.SameFigures(second));
        Assert.True(first.SameFigures(new SalesDailyFact { Net = 10m, Total = 12m }));
    }
}
