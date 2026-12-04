// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class InventoryValuationShaperTests
{
    private static readonly Guid Centro = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Norte = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid Bebidas = Guid.Parse("00000000-0000-0000-0000-00000000ca01");
    private static readonly Guid Aseo = Guid.Parse("00000000-0000-0000-0000-00000000ca02");

    private static readonly IReadOnlyDictionary<Guid, string> Branches = new Dictionary<Guid, string> { [Centro] = "Centro", [Norte] = "Norte" };

    private static readonly IReadOnlyDictionary<Guid, string> Categories = new Dictionary<Guid, string> { [Bebidas] = "Bebidas", [Aseo] = "Aseo" };

    private static SellableVariant Variant(Guid id, string sku, decimal cost, Guid? category, bool track = true) =>
        new(id, Guid.NewGuid(), category, sku, "Producto " + sku, 1m, cost, track, SellBy.Unit, "UN", false, false, false, true, false, null, null);

    private static (IReadOnlyDictionary<Guid, SellableVariant> Variants, Guid Cola, Guid Soap, Guid Plain, Guid Service) Catalog()
    {
        var cola = Guid.NewGuid();
        var soap = Guid.NewGuid();
        var plain = Guid.NewGuid();
        var service = Guid.NewGuid();
        var variants = new Dictionary<Guid, SellableVariant>
        {
            [cola] = Variant(cola, "BEB-001", 500m, Bebidas),
            [soap] = Variant(soap, "ASE-001", 700m, Aseo),
            [plain] = Variant(plain, "ZZZ-001", 100m, null),
            [service] = Variant(service, "SRV-001", 100m, null, track: false),
        };
        return (variants, cola, soap, plain, service);
    }

    private static ValuationLines Value(IEnumerable<StockValuationRow> stock, IReadOnlyDictionary<Guid, SellableVariant> variants, Guid? category = null, bool includeZero = false) =>
        InventoryValuationShaper.Value(stock, variants, Branches, Categories, category, includeZero);

    [Fact]
    public void Value_WithAnAverageCost_UsesItAndRoundsToFourDecimals()
    {
        var (variants, cola, _, _, _) = Catalog();

        var result = Value([new StockValuationRow(Centro, cola, 24m, 1800m)], variants);

        var line = Assert.Single(result.Lines);
        Assert.Equal(1800m, line.UnitCost);
        Assert.Equal("AVERAGE", line.CostSource);
        Assert.Equal(43200m, line.Value);
        Assert.Equal(0, result.CatalogCostCount);
    }

    [Fact]
    public void Value_WithoutAnAverageCost_FallsBackToTheCatalogCost()
    {
        var (variants, cola, _, _, _) = Catalog();

        var result = Value([new StockValuationRow(Centro, cola, 10m, 0m)], variants);

        var line = Assert.Single(result.Lines);
        Assert.Equal(500m, line.UnitCost);
        Assert.Equal("CATALOG", line.CostSource);
        Assert.Equal(5000m, line.Value);
        Assert.Equal(1, result.CatalogCostCount);
    }

    [Fact]
    public void Value_RoundsTheValueAwayFromZeroAtFourDecimals()
    {
        var (variants, cola, _, _, _) = Catalog();

        var result = Value([new StockValuationRow(Centro, cola, 1m, 0.00025m)], variants);

        Assert.Equal(0.0003m, result.Lines[0].Value);
    }

    [Fact]
    public void Value_WithNegativeStock_IsWorthZeroAndCounted()
    {
        var (variants, cola, _, _, _) = Catalog();

        var result = Value([new StockValuationRow(Centro, cola, -3m, 1000m)], variants);

        Assert.Equal(0m, Assert.Single(result.Lines).Value);
        Assert.Equal(-3m, result.Lines[0].OnHand);
        Assert.Equal(1, result.NegativeCount);
    }

    [Fact]
    public void Value_OmitsZeroRowsUnlessAskedAndNeverCountsThemNegative()
    {
        var (variants, cola, soap, _, _) = Catalog();
        var stock = new[] { new StockValuationRow(Centro, cola, 0m, 900m), new StockValuationRow(Centro, soap, 2m, 700m) };

        var without = Value(stock, variants);
        var with = Value(stock, variants, includeZero: true);

        Assert.Equal([soap], without.Lines.Select(line => line.VariantId));
        Assert.Equal(2, with.Lines.Count);
        Assert.Equal(0, with.NegativeCount);
    }

    [Fact]
    public void Value_SkipsUntrackedAndUnknownVariants()
    {
        var (variants, cola, _, _, service) = Catalog();
        var stock = new[]
        {
            new StockValuationRow(Centro, cola, 1m, 10m),
            new StockValuationRow(Centro, service, 5m, 10m),
            new StockValuationRow(Centro, Guid.NewGuid(), 5m, 10m),
        };

        var result = Value(stock, variants);

        Assert.Equal([cola], result.Lines.Select(line => line.VariantId));
    }

    [Fact]
    public void Value_WithACategoryFilter_KeepsOnlyThatCategory()
    {
        var (variants, cola, soap, _, _) = Catalog();
        var stock = new[] { new StockValuationRow(Centro, cola, 1m, 10m), new StockValuationRow(Centro, soap, 1m, 10m) };

        var result = Value(stock, variants, Aseo);

        Assert.Equal([soap], result.Lines.Select(line => line.VariantId));
        Assert.Equal("Aseo", result.Lines[0].CategoryName);
    }

    [Fact]
    public void Value_OrdersByBranchNameThenSku()
    {
        var (variants, cola, soap, plain, _) = Catalog();
        var stock = new[]
        {
            new StockValuationRow(Norte, cola, 1m, 10m),
            new StockValuationRow(Centro, plain, 1m, 10m),
            new StockValuationRow(Centro, cola, 1m, 10m),
            new StockValuationRow(Centro, soap, 1m, 10m),
        };

        var result = Value(stock, variants);

        Assert.Equal(["Centro/ASE-001", "Centro/BEB-001", "Centro/ZZZ-001", "Norte/BEB-001"], result.Lines.Select(line => $"{line.BranchName}/{line.Sku}"));
    }

    [Fact]
    public void Rows_ByVariant_UsesTheSpecShape()
    {
        var (variants, cola, _, _, _) = Catalog();
        var result = Value([new StockValuationRow(Centro, cola, 24m, 1800m)], variants);

        var row = Assert.Single(InventoryValuationShaper.Rows(result.Lines, "variant"));

        Assert.Equal(
            ["branch_id", "branch_name", "variant_id", "sku", "name", "category_id", "category_name", "on_hand", "unit_cost", "cost_source", "value"],
            row.Keys);
        Assert.Equal("24.000", row["on_hand"]);
        Assert.Equal("1800.0000", row["unit_cost"]);
        Assert.Equal("43200.0000", row["value"]);
        Assert.Equal("AVERAGE", row["cost_source"]);
    }

    [Fact]
    public void Rows_ByCategory_SumsAndPutsNoCategoryLast()
    {
        var (variants, cola, soap, plain, _) = Catalog();
        var stock = new[]
        {
            new StockValuationRow(Centro, plain, 2m, 100m),
            new StockValuationRow(Centro, cola, 10m, 500m),
            new StockValuationRow(Norte, cola, 5m, 400m),
            new StockValuationRow(Centro, soap, 1m, 700m),
            new StockValuationRow(Centro, Guid.Parse("00000000-0000-0000-0000-000000000099"), 1m, 1m),
        };

        var rows = InventoryValuationShaper.Rows(Value(stock, variants).Lines, "category");

        Assert.Equal(["Aseo", "Bebidas", "Sin categoría"], rows.Select(row => (string)row["category_name"]!));
        Assert.Equal(["category_id", "category_name", "variants", "on_hand", "value"], rows[1].Keys);
        Assert.Equal(1, rows[1]["variants"]);
        Assert.Equal("15.000", rows[1]["on_hand"]);
        Assert.Equal("7000.0000", rows[1]["value"]);
        Assert.Null(rows[2]["category_id"]);
        Assert.Equal("200.0000", rows[2]["value"]);
    }

    [Fact]
    public void Rows_ByBranch_CountsDistinctVariantsAndOrdersByName()
    {
        var (variants, cola, soap, _, _) = Catalog();
        var stock = new[]
        {
            new StockValuationRow(Norte, cola, 5m, 400m),
            new StockValuationRow(Centro, cola, 10m, 500m),
            new StockValuationRow(Centro, soap, 2m, 700m),
        };

        var rows = InventoryValuationShaper.Rows(Value(stock, variants).Lines, "branch");

        Assert.Equal(["Centro", "Norte"], rows.Select(row => (string)row["branch_name"]!));
        Assert.Equal(["branch_id", "branch_name", "variants", "on_hand", "value"], rows[0].Keys);
        Assert.Equal(2, rows[0]["variants"]);
        Assert.Equal("12.000", rows[0]["on_hand"]);
        Assert.Equal("6400.0000", rows[0]["value"]);
        Assert.Equal("2000.0000", rows[1]["value"]);
    }

    [Fact]
    public void Rows_WithNegativeStock_KeepsItsQuantityInTheGroupButNotItsValue()
    {
        var (variants, cola, _, _, _) = Catalog();
        var stock = new[] { new StockValuationRow(Centro, cola, 10m, 500m), new StockValuationRow(Norte, cola, -3m, 500m) };

        var row = Assert.Single(InventoryValuationShaper.Rows(Value(stock, variants).Lines, "category"));

        Assert.Equal("7.000", row["on_hand"]);
        Assert.Equal("5000.0000", row["value"]);
        Assert.Equal(1, row["variants"]);
    }
}
