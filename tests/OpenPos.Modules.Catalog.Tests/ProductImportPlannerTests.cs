// SPDX-License-Identifier: AGPL-3.0-or-later
using NSubstitute;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Application.Imports;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Tests;

public sealed class ProductImportPlannerTests
{
    private static readonly ImportOptions Strict = new(',', false, false);

    private static CsvDocument Document(string[] header, params string[][] rows) =>
        new(header, [.. rows.Select((values, i) => new CsvRow(i + 2, header.Zip(values).ToDictionary(p => p.First, p => p.Second)))]);

    private static ProductImportPlanner Planner(params ExistingVariant[] existing)
    {
        var lookups = Substitute.For<IProductImportLookups>();
        lookups.GetBySkusAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(ci => existing.Where(e => ci.Arg<IReadOnlyCollection<string>>().Contains(e.Sku.ToLowerInvariant())).ToDictionary(e => e.Sku, StringComparer.OrdinalIgnoreCase));
        lookups.GetBarcodeOwnersAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(ci => existing.SelectMany(e => e.Barcodes.Select(b => new BarcodeOwner(b, e.VariantId, e.Sku))).Where(o => ci.Arg<IReadOnlyCollection<string>>().Contains(o.Code)).ToList());
        lookups.GetTaxProfileIdsByNameAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, Guid> { ["iva 19%"] = Guid.Parse("00000000-0000-0000-0000-000000000019") });
        lookups.GetCategoriesAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new ProductImportPlanner(lookups);
    }

    private static ExistingVariant Existing(string sku = "A-1", decimal price = 100m, params string[] barcodes) =>
        new(Guid.NewGuid(), Guid.NewGuid(), sku, "Nombre", null, null, true, SellBy.Unit, "unit", false, price, 50m, null, ItemStatus.Active, barcodes);

    [Fact]
    public async Task Create_rows_need_name_and_price()
    {
        var plan = await Planner().PlanAsync(Document(["sku", "name", "price"], ["N-1", "", ""]), ImportMode.Upsert, Strict, default);

        plan.Rows[0].Action.ShouldBe(RowAction.Invalid);
        plan.Issues.Select(i => (i.Column, i.Code)).ShouldBe([("name", "MISSING_REQUIRED"), ("price", "MISSING_REQUIRED")], ignoreOrder: true);
        plan.Counts.ErrorRows.ShouldBe(1);
    }

    [Fact]
    public async Task Rows_equal_to_the_catalog_are_unchanged()
    {
        var existing = Existing("A-1", 100m, "7702004003508");
        var plan = await Planner(existing).PlanAsync(
            Document(["sku", "name", "price", "cost", "barcode", "sell_by", "track_stock"], ["a-1", "Nombre", "100.0000", "50.0000", "7702004003508", "UNIT", "true"]),
            ImportMode.Upsert,
            Strict,
            default);

        plan.Rows[0].Action.ShouldBe(RowAction.Unchanged);
        plan.Counts.UnchangedRows.ShouldBe(1);
    }

    [Fact]
    public async Task A_changed_price_or_a_new_barcode_is_an_update()
    {
        var existing = Existing("A-1", 100m, "7702004003508");
        var planner = Planner(existing);

        (await planner.PlanAsync(Document(["sku", "price"], ["A-1", "120"]), ImportMode.Upsert, Strict, default)).Rows[0].Action.ShouldBe(RowAction.Update);
        (await planner.PlanAsync(Document(["sku", "barcode"], ["A-1", "4006381333931"]), ImportMode.Upsert, Strict, default)).Rows[0].Action.ShouldBe(RowAction.Update);
        (await planner.PlanAsync(Document(["sku", "barcode"], ["A-1", "7702004003508"]), ImportMode.Upsert, Strict, default)).Rows[0].Action.ShouldBe(RowAction.Unchanged);
    }

    [Fact]
    public async Task Modes_restrict_what_a_row_may_do()
    {
        var planner = Planner(Existing("A-1"));
        var file = Document(["sku", "name", "price"], ["A-1", "X", "5"], ["B-1", "Y", "5"]);

        (await planner.PlanAsync(file, ImportMode.CreateOnly, Strict, default)).Issues.Select(i => i.Code).ShouldBe(["SKU_EXISTS"]);
        (await planner.PlanAsync(file, ImportMode.UpdateOnly, Strict, default)).Issues.Select(i => i.Code).ShouldBe(["SKU_NOT_FOUND"]);
        (await planner.PlanAsync(file, ImportMode.Upsert, Strict, default)).Issues.ShouldBeEmpty();
    }

    [Fact]
    public async Task Barcodes_owned_by_another_sku_are_taken_and_the_same_sku_may_keep_its_own()
    {
        var planner = Planner(Existing("A-1", 100m, "7702004003508"));

        var plan = await planner.PlanAsync(Document(["sku", "name", "price", "barcode"], ["B-1", "Otro", "5", "7702004003508"], ["A-1", "Nombre", "100", "7702004003508"]), ImportMode.Upsert, Strict, default);

        plan.Issues.Select(i => (i.Row, i.Code)).ShouldBe([(2, "BARCODE_TAKEN")]);
    }

    [Fact]
    public async Task Tax_profiles_resolve_by_name_ignoring_case()
    {
        var plan = await Planner().PlanAsync(Document(["sku", "name", "price", "tax_profile"], ["N-1", "X", "5", "IVA 19%"], ["N-2", "Y", "5", "nope"]), ImportMode.Upsert, Strict, default);

        plan.Rows[0].Values.TaxProfileId.ShouldBe(Guid.Parse("00000000-0000-0000-0000-000000000019"));
        plan.Issues.Select(i => i.Code).ShouldBe(["UNKNOWN_TAX_PROFILE"]);
    }

    [Fact]
    public async Task Unknown_columns_are_warnings_not_errors()
    {
        var plan = await Planner().PlanAsync(Document(["sku", "name", "price", "color"], ["N-1", "X", "5", "rojo"]), ImportMode.Upsert, Strict, default);

        plan.Counts.ErrorRows.ShouldBe(0);
        plan.Issues.Single().Code.ShouldBe("UNKNOWN_COLUMN_IGNORED");
        plan.Issues.Single().IsWarning.ShouldBeTrue();
    }

    [Fact]
    public async Task Category_paths_are_created_once_and_planned_in_parent_first_order()
    {
        var options = new ImportOptions(',', false, true);
        var plan = await Planner().PlanAsync(
            Document(["sku", "name", "price", "category_path"], ["N-1", "X", "5", "Bebidas > Gaseosas"], ["N-2", "Y", "5", "bebidas > gaseosas"], ["N-3", "Z", "5", "Bebidas > Jugos"]),
            ImportMode.Upsert,
            options,
            default);

        plan.CategoriesToCreate.Select(c => c.Name).ShouldBe(["Bebidas", "Gaseosas", "Jugos"]);
        plan.CategoriesToCreate[1].ParentId.ShouldBe(plan.CategoriesToCreate[0].Id);
        plan.Rows[0].Values.CategoryId.ShouldBe(plan.Rows[1].Values.CategoryId);
    }
}
