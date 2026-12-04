// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>REP-05: the inventory valuation over the stock levels of Inventory and the catalog costs.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReportingInventoryValuationTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private Task SeedStockAsync(Guid branch, Product product, decimal onHand, decimal avgCost) =>
        ExecuteSqlAsync(
            """
            INSERT INTO inventory.stock_levels (branch_id, variant_id, on_hand, reserved, avg_cost, version, created_at, updated_at)
            VALUES (@branch, @variant, @onHand, 0, @avg, 1, now(), now())
            """,
            ("branch", branch),
            ("variant", product.VariantId),
            ("onHand", onHand),
            ("avg", avgCost));

    private async Task<Guid> SecondBranchAsync()
    {
        var id = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            "INSERT INTO organization.branches (id, code, name, status, is_main, version, created_at, updated_at) VALUES (@id, 'SUC2', 'Sucursal 2', 'ACTIVE', false, 1, now(), now())",
            ("id", id));
        return id;
    }

    private static string[] CsvLines(byte[] content)
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, content[..3]);
        return Encoding.UTF8.GetString(content, 3, content.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public async Task Valuation_WithAverageAndCatalogCost_ValuesEachStockLevelAndTotalsThem()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var category = (await CreateCategoryAsync(admin, "Bebidas"))["id"]!.GetValue<Guid>();
        var cola = await NewProductAsync("Gaseosa 400 ml", "3500.0000", category);
        var water = await NewProductAsync("Agua", "2000.0000", category);
        await SeedStockAsync(setup.BranchId, cola, 24m, 1800m);
        await SeedStockAsync(setup.BranchId, water, 10m, 0m);

        var report = await ReportAsync(admin, "inventory-valuation");

        Assert.Equal("COP", report["currency"]!.GetValue<string>());
        Assert.Equal("variant", report["group_by"]!.GetValue<string>());
        Assert.True(DateTimeOffset.TryParse(report["as_of"]!.GetValue<string>(), out var asOf));
        Assert.True(Math.Abs((DateTimeOffset.UtcNow - asOf).TotalMinutes) < 5);
        var colaRow = Row(report, "variant_id", cola.VariantId.ToString());
        Assert.Equal(setup.BranchId.ToString(), colaRow["branch_id"]!.GetValue<string>());
        Assert.Equal("Sucursal principal", colaRow["branch_name"]!.GetValue<string>());
        Assert.Equal(cola.Sku, colaRow["sku"]!.GetValue<string>());
        Assert.Equal(category.ToString(), colaRow["category_id"]!.GetValue<string>());
        Assert.Equal("Bebidas", colaRow["category_name"]!.GetValue<string>());
        Assert.Equal("24.000", colaRow["on_hand"]!.GetValue<string>());
        Assert.Equal("1800.0000", colaRow["unit_cost"]!.GetValue<string>());
        Assert.Equal("AVERAGE", colaRow["cost_source"]!.GetValue<string>());
        Assert.Equal("43200.0000", colaRow["value"]!.GetValue<string>());
        var waterRow = Row(report, "variant_id", water.VariantId.ToString());
        Assert.Equal("1000.0000", waterRow["unit_cost"]!.GetValue<string>());
        Assert.Equal("CATALOG", waterRow["cost_source"]!.GetValue<string>());
        Assert.Equal("10000.0000", waterRow["value"]!.GetValue<string>());
        var totals = report["totals"]!;
        Assert.Equal("34.000", totals["on_hand"]!.GetValue<string>());
        Assert.Equal("53200.0000", totals["value"]!.GetValue<string>());
        Assert.Equal(2, totals["rows"]!.GetValue<int>());
        Assert.Equal(0, totals["negative_count"]!.GetValue<int>());
        Assert.Equal(1, totals["catalog_cost_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Valuation_WithNegativeAndZeroStock_ValuesNegativeAsZeroAndOmitsZeroRowsUnlessAsked()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var negative = await NewProductAsync("Sobrevendido");
        var empty = await NewProductAsync("Agotado");
        var normal = await NewProductAsync("Normal");
        await SeedStockAsync(setup.BranchId, negative, -3m, 1000m);
        await SeedStockAsync(setup.BranchId, empty, 0m, 900m);
        await SeedStockAsync(setup.BranchId, normal, 2m, 1500m);

        var report = await ReportAsync(admin, "inventory-valuation");
        var withZero = await ReportAsync(admin, "inventory-valuation?include_zero=true");

        var row = Row(report, "variant_id", negative.VariantId.ToString());
        Assert.Equal("-3.000", row["on_hand"]!.GetValue<string>());
        Assert.Equal("0.0000", row["value"]!.GetValue<string>());
        Assert.Equal(1, report["totals"]!["negative_count"]!.GetValue<int>());
        Assert.Equal("3000.0000", report["totals"]!["value"]!.GetValue<string>());
        Assert.Equal(2, report["data"]!.AsArray().Count);
        Assert.Equal(3, withZero["data"]!.AsArray().Count);
        Assert.Equal("0.0000", Row(withZero, "variant_id", empty.VariantId.ToString())["value"]!.GetValue<string>());
    }

    [Fact]
    public async Task Valuation_SkipsProductsThatDoNotTrackStock()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var tracked = await NewProductAsync("Controlado");
        var service = await PlainProductAsync("Servicio", "1000.0000");
        await SeedStockAsync(setup.BranchId, tracked, 1m, 10m);
        await SeedStockAsync(setup.BranchId, service, 5m, 10m);

        var report = await ReportAsync(admin, "inventory-valuation");

        Assert.Equal([tracked.VariantId.ToString()], report["data"]!.AsArray().Select(row => row!["variant_id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Valuation_WithACategoryFilterOrGrouping_FiltersAndSummarizes()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var other = await SecondBranchAsync();
        var bebidas = (await CreateCategoryAsync(admin, "Bebidas"))["id"]!.GetValue<Guid>();
        var aseo = (await CreateCategoryAsync(admin, "Aseo"))["id"]!.GetValue<Guid>();
        var cola = await NewProductAsync("Gaseosa", "3500.0000", bebidas);
        var water = await NewProductAsync("Agua", "2000.0000", bebidas);
        var soap = await NewProductAsync("Jabón", "4000.0000", aseo);
        var plain = await NewProductAsync("Sin categoría");
        await SeedStockAsync(setup.BranchId, cola, 10m, 500m);
        await SeedStockAsync(other, cola, 5m, 400m);
        await SeedStockAsync(setup.BranchId, water, 4m, 250m);
        await SeedStockAsync(setup.BranchId, soap, 1m, 700m);
        await SeedStockAsync(setup.BranchId, plain, 1m, 100m);

        var onlyDrinks = await ReportAsync(admin, $"inventory-valuation?category_id={bebidas}");
        var byCategory = await ReportAsync(admin, "inventory-valuation?group_by=category");
        var byBranch = await ReportAsync(admin, "inventory-valuation?group_by=branch");
        var inOtherBranch = await ReportAsync(admin, $"inventory-valuation?branch_id={other}");

        Assert.Equal(3, onlyDrinks["data"]!.AsArray().Count);
        Assert.Equal("8000.0000", onlyDrinks["totals"]!["value"]!.GetValue<string>());
        Assert.Equal(["Aseo", "Bebidas", "Sin categoría"], byCategory["data"]!.AsArray().Select(row => row!["category_name"]!.GetValue<string>()));
        var drinks = Row(byCategory, "category_name", "Bebidas");
        Assert.Equal(2, drinks["variants"]!.GetValue<int>());
        Assert.Equal("19.000", drinks["on_hand"]!.GetValue<string>());
        Assert.Equal("8000.0000", drinks["value"]!.GetValue<string>());
        Assert.Equal(3, byCategory["totals"]!["rows"]!.GetValue<int>());
        Assert.Equal(["Sucursal 2", "Sucursal principal"], byBranch["data"]!.AsArray().Select(row => row!["branch_name"]!.GetValue<string>()));
        Assert.Equal(1, Row(byBranch, "branch_id", other.ToString())["variants"]!.GetValue<int>());
        Assert.Equal("2000.0000", Row(byBranch, "branch_id", other.ToString())["value"]!.GetValue<string>());
        Assert.Single(inOtherBranch["data"]!.AsArray());
    }

    [Fact]
    public async Task Valuation_WithInvalidGrouping_ReturnsTheSpecErrors()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "TOO_MANY_DIMENSIONS"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/inventory-valuation?group_by=variant,branch")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/inventory-valuation?group_by=day")));
    }

    [Fact]
    public async Task Valuation_RequiresItsPermissionAndTheBranchScope()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var other = await SecondBranchAsync();
        var cola = await NewProductAsync("Gaseosa");
        await SeedStockAsync(setup.BranchId, cola, 10m, 500m);
        await SeedStockAsync(other, cola, 2m, 500m);
        var scoped = CreateBranchClient(other, PermissionCodes.ReportsInventoryRead);
        var sales = CreateAuthenticatedClient(PermissionCodes.ReportsSalesRead);

        var mine = await ReportAsync(scoped, "inventory-valuation");
        var everything = await ReportAsync(admin, "inventory-valuation");
        var forbidden = await FailureAsync(await GetAsync(scoped, $"/api/v1/reports/inventory-valuation?branch_id={setup.BranchId}"));

        Assert.Single(mine["data"]!.AsArray());
        Assert.Equal("1000.0000", mine["totals"]!["value"]!.GetValue<string>());
        Assert.Equal(2, everything["data"]!.AsArray().Count);
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(sales, "/api/v1/reports/inventory-valuation")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(scoped, "/api/v1/reports/inventory-valuation?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(NewClient(), "/api/v1/reports/inventory-valuation")).StatusCode);
    }

    [Fact]
    public async Task Valuation_Csv_HasSpanishTitlesNumbersAndIsAudited()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var category = (await CreateCategoryAsync(admin, "Bebidas"))["id"]!.GetValue<Guid>();
        var cola = await NewProductAsync("Gaseosa 400 ml", "3500.0000", category);
        await SeedStockAsync(setup.BranchId, cola, 24m, 1800m);

        var response = await GetAsync(admin, "/api/v1/reports/inventory-valuation?format=csv");
        var lines = CsvLines(await response.Content.ReadAsByteArrayAsync());
        var byCategory = CsvLines(await (await GetAsync(admin, "/api/v1/reports/inventory-valuation?format=csv&group_by=category&delimiter=semicolon")).Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("inventory-valuation_", response.Content.Headers.ContentDisposition!.FileName);
        Assert.Equal("Sucursal,SKU,Producto,Categoría,Existencias,Costo unitario (COP),Origen del costo,Valor (COP)", lines[0]);
        Assert.StartsWith($"Sucursal principal,{cola.Sku},Gaseosa 400 ml,Bebidas,24", lines[1]);
        Assert.EndsWith(",1800,AVERAGE,43200", lines[1]);
        Assert.Equal("Categoría;Productos;Existencias;Valor (COP)", byCategory[0]);
        Assert.StartsWith("Bebidas;1;24", byCategory[1]);
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'report.exported' AND entity_id = 'inventory-valuation'"));
    }

    [Fact]
    public async Task Valuation_Pdf_IsGenerated()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var response = await GetAsync(admin, "/api/v1/reports/inventory-valuation?format=pdf&page_size=letter");

        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Valuation_Definition_RebuildsTheSnapshotForTheExportWorker()
    {
        var setup = await CompleteSetupAsync();
        var cola = await NewProductAsync("Gaseosa");
        await SeedStockAsync(setup.BranchId, cola, 3m, 100m);
        var parameters = new InventoryValuationParameters("branch", null, null, false, "admin", null);

        var table = await WithScopeAsync(sp => WithActor(sp, setup.AdminUserId).GetServices<IReportDefinition>().Single(definition => definition.Name == "inventory-valuation").BuildAsync(parameters.ToJson()));

        Assert.True(table.IsSuccess, table.IsFailure ? table.Error.Detail : null);
        Assert.Equal("Inventario valorizado", table.Value.Title);
        Assert.Equal(["Sucursal", "Productos", "Existencias", "Valor (COP)"], table.Value.Columns.Select(column => column.DisplayHeader));
        Assert.Equal(300m, table.Value.Rows[0][3]);
    }

    private static IServiceProvider WithActor(IServiceProvider sp, Guid userId)
    {
        ((IActorImpersonation)sp.GetRequiredService<ICurrentActor>()).ActAs(userId, null);
        return sp;
    }

    [Fact]
    public async Task ValuationJob_WhenTheCreatorLosesTheBranchBeforeTheWorkerRuns_Fails()
    {
        using var _ = LowerSyncExportLimit();
        var setup = await CompleteSetupAsync();
        var other = await SecondBranchAsync();
        var client = CreateBranchClient(setup.BranchId, PermissionCodes.ReportsInventoryRead, "reports.export");
        var accepted = await OkAsync(await GetAsync(client, "/api/v1/reports/inventory-valuation?format=csv"), HttpStatusCode.Accepted);
        var jobId = accepted["job_id"]!.GetValue<Guid>();
        var creator = await ScalarAsync<Guid>("SELECT created_by FROM reporting.export_jobs WHERE id = @id", ("id", jobId));
        await ExecuteSqlAsync("UPDATE identity.user_roles SET branch_id = @branch WHERE user_id = @user", ("branch", other), ("user", creator));

        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());

        Assert.Equal("FAILED", await ScalarAsync<string>("SELECT status FROM reporting.export_jobs WHERE id = @id", ("id", jobId)));
    }

    [Fact]
    public async Task ValuationJob_AfterTheCreatorLosesThePermissionOrTheBranch_CannotBeReadOrDownloaded()
    {
        using var _ = LowerSyncExportLimit();
        var setup = await CompleteSetupAsync();
        var other = await SecondBranchAsync();
        var client = CreateBranchClient(setup.BranchId, PermissionCodes.ReportsInventoryRead, "reports.export");
        var accepted = await OkAsync(await GetAsync(client, "/api/v1/reports/inventory-valuation?format=csv"), HttpStatusCode.Accepted);
        var jobId = accepted["job_id"]!.GetValue<Guid>();
        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
        var creator = await ScalarAsync<Guid>("SELECT created_by FROM reporting.export_jobs WHERE id = @id", ("id", jobId));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, $"/api/v1/exports/{jobId}/download")).StatusCode);

        await ExecuteSqlAsync("UPDATE identity.user_roles SET branch_id = @branch WHERE user_id = @user", ("branch", other), ("user", creator));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}")).StatusCode);

        await ExecuteSqlAsync("UPDATE identity.user_roles SET branch_id = @branch WHERE user_id = @user", ("branch", setup.BranchId), ("user", creator));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, $"/api/v1/exports/{jobId}/download")).StatusCode);
        await RevokePermissionAsync(creator, PermissionCodes.ReportsInventoryRead);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}/download")).StatusCode);
    }
}
