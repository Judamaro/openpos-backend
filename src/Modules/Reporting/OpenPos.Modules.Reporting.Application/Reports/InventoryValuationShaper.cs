// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>One stock level valued (REP-05 RN-3 and RN-4).</summary>
/// <param name="BranchId">The branch.</param>
/// <param name="BranchName">The branch name.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The product name with the variant suffix.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="CategoryName">The category name, or null.</param>
/// <param name="OnHand">The units on hand.</param>
/// <param name="UnitCost">The unit cost used: the average cost, or the catalog cost when there is no average.</param>
/// <param name="CostSource"><c>AVERAGE</c> or <c>CATALOG</c>.</param>
/// <param name="Value">The value (0 when the stock is not positive).</param>
public sealed record ValuationLine(
    Guid BranchId,
    string BranchName,
    Guid VariantId,
    string Sku,
    string Name,
    Guid? CategoryId,
    string? CategoryName,
    decimal OnHand,
    decimal UnitCost,
    string CostSource,
    decimal Value);

/// <summary>The valued stock levels and the counters that only make sense before grouping.</summary>
/// <param name="Lines">The valued levels ordered by branch name and SKU.</param>
/// <param name="NegativeCount">The levels with negative on hand.</param>
/// <param name="CatalogCostCount">The levels valued with the catalog cost.</param>
public sealed record ValuationLines(IReadOnlyList<ValuationLine> Lines, int NegativeCount, int CatalogCostCount);

/// <summary>Pure shaping of the inventory valuation: values the stock levels and groups them. No I/O, so the rules are unit tested.</summary>
public static class InventoryValuationShaper
{
    /// <summary>The label of the products without a category.</summary>
    public const string NoCategoryName = "Sin categoría";

    /// <summary>Values the stock levels: only tracked variants known to the catalog, optionally one category, zero rows only on request.</summary>
    /// <param name="stock">The stock levels of Inventory.</param>
    /// <param name="variants">The catalog variants by id.</param>
    /// <param name="branchNames">The branch names by id.</param>
    /// <param name="categoryNames">The category names by id.</param>
    /// <param name="categoryId">Keep only this category, or null.</param>
    /// <param name="includeZero">Keep the rows with on_hand = 0.</param>
    /// <returns>The valued lines.</returns>
    public static ValuationLines Value(
        IEnumerable<StockValuationRow> stock,
        IReadOnlyDictionary<Guid, SellableVariant> variants,
        IReadOnlyDictionary<Guid, string> branchNames,
        IReadOnlyDictionary<Guid, string> categoryNames,
        Guid? categoryId,
        bool includeZero)
    {
        var lines = new List<ValuationLine>();
        int negative = 0, catalogCost = 0;
        foreach (var level in stock)
        {
            if (!variants.TryGetValue(level.VariantId, out var variant) || !variant.TrackStock)
            {
                continue;
            }

            if ((categoryId is { } category && variant.CategoryId != category) || (!includeZero && level.OnHand == 0m))
            {
                continue;
            }

            var fromAverage = level.AvgCost > 0m;
            var unitCost = fromAverage ? level.AvgCost : variant.Cost;
            var value = level.OnHand > 0m ? decimal.Round(level.OnHand * unitCost, 4, MidpointRounding.AwayFromZero) : 0m;
            negative += level.OnHand < 0m ? 1 : 0;
            catalogCost += fromAverage ? 0 : 1;
            lines.Add(new ValuationLine(
                level.BranchId,
                branchNames.GetValueOrDefault(level.BranchId) ?? level.BranchId.ToString(),
                level.VariantId,
                variant.Sku,
                variant.DisplayName,
                variant.CategoryId,
                variant.CategoryId is { } id ? categoryNames.GetValueOrDefault(id) ?? id.ToString() : null,
                level.OnHand,
                unitCost,
                fromAverage ? "AVERAGE" : "CATALOG",
                value));
        }

        var ordered = lines
            .OrderBy(line => line.BranchName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.Sku, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.BranchId)
            .ThenBy(line => line.VariantId)
            .ToList();
        return new ValuationLines(ordered, negative, catalogCost);
    }

    /// <summary>Shapes the valued lines as the rows of the report.</summary>
    /// <param name="lines">The valued lines (ordered by branch name and SKU).</param>
    /// <param name="groupBy"><c>variant</c>, <c>category</c> or <c>branch</c>.</param>
    /// <returns>One dictionary per row, in the order of the spec (RN-7).</returns>
    public static IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows(IReadOnlyList<ValuationLine> lines, string groupBy) =>
        groupBy switch
        {
            "category" => [.. lines
                .GroupBy(line => line.CategoryId)
                .OrderBy(group => group.Key is null ? 1 : 0)
                .ThenBy(group => group.First().CategoryName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(group => group.Key)
                .Select(group => Summary("category", group.Key, group.First().CategoryName ?? NoCategoryName, group))],
            "branch" => [.. lines
                .GroupBy(line => line.BranchId)
                .OrderBy(group => group.First().BranchName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(group => group.Key)
                .Select(group => Summary("branch", group.Key, group.First().BranchName, group))],
            _ => [.. lines.Select(line => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["branch_id"] = line.BranchId,
                ["branch_name"] = line.BranchName,
                ["variant_id"] = line.VariantId,
                ["sku"] = line.Sku,
                ["name"] = line.Name,
                ["category_id"] = line.CategoryId,
                ["category_name"] = line.CategoryName,
                ["on_hand"] = Quantity(line.OnHand),
                ["unit_cost"] = Money(line.UnitCost),
                ["cost_source"] = line.CostSource,
                ["value"] = Money(line.Value),
            })],
        };

    /// <summary>Formats a quantity with three decimals.</summary>
    /// <param name="value">The quantity.</param>
    /// <returns>The string.</returns>
    public static string Quantity(decimal value) => value.ToString("F3", CultureInfo.InvariantCulture);

    /// <summary>Formats an amount with four decimals.</summary>
    /// <param name="value">The amount.</param>
    /// <returns>The string.</returns>
    public static string Money(decimal value) => value.ToString("F4", CultureInfo.InvariantCulture);

    private static IReadOnlyDictionary<string, object?> Summary(string dimension, Guid? id, string name, IEnumerable<ValuationLine> group)
    {
        var members = group.ToList();
        return new Dictionary<string, object?>
        {
            [dimension + "_id"] = id,
            [dimension + "_name"] = name,
            ["variants"] = members.Select(line => line.VariantId).Distinct().Count(),
            ["on_hand"] = Quantity(members.Sum(line => line.OnHand)),
            ["value"] = Money(members.Sum(line => line.Value)),
        };
    }
}
