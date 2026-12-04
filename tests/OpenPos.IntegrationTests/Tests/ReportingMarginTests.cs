// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>REP-04: the margin report over the cost of the sales facts, its permission, its audit trail and its export.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReportingMarginTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private const string Margin = "reports.margin.read";

    /// <summary>A sale of one line of <paramref name="variant"/> with the given net and cost snapshot (cost per unit = cost / quantity).</summary>
    private static SaleCompleted SaleWithCost(Guid branch, Guid register, DateTimeOffset at, Guid variant, decimal net, decimal cost, decimal quantity = 1m)
    {
        var sale = CompletedEvent(branch, register, Guid.NewGuid(), at, net, variant: variant, quantity: quantity);
        return sale with { Lines = [sale.Lines[0] with { UnitCost = cost / quantity }] };
    }

    private async Task<(Guid Bebidas, Guid Aseo, Guid Cola, Guid Jabon)> CatalogAsync(HttpClient admin)
    {
        var bebidas = (await CreateCategoryAsync(admin, "Bebidas"))["id"]!.GetValue<Guid>();
        var aseo = (await CreateCategoryAsync(admin, "Aseo"))["id"]!.GetValue<Guid>();
        var cola = await NewProductAsync("Gaseosa", "5000.0000", bebidas);
        var jabon = await NewProductAsync("Jabón", "5000.0000", aseo);
        return (bebidas, aseo, cola.VariantId, jabon.VariantId);
    }

    [Fact]
    public async Task Margin_ByCategory_ShowsNetCostMarginAndPercentOfEveryRowAndOfTheTotals()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (bebidas, aseo, cola, jabon) = await CatalogAsync(admin);
        var now = DateTimeOffset.UtcNow;
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, now, cola, 1000000m, 650000m, 10m), setup.BranchId);
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, now, jabon, 100000m, 60000m, 2m), setup.BranchId);
        await ProcessOutboxAsync();
        var today = await TodayAsync();

        var report = await ReportAsync(admin, $"margin?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=category");

        var drinks = Row(report, "category", bebidas.ToString());
        Assert.Equal("Bebidas", drinks["category_name"]!.GetValue<string>());
        Assert.Equal("1000000.0000", drinks["net"]!.GetValue<string>());
        Assert.Equal("650000.0000", drinks["cost"]!.GetValue<string>());
        Assert.Equal("350000.0000", drinks["gross_margin"]!.GetValue<string>());
        Assert.Equal("35.00", drinks["margin_pct"]!.GetValue<string>());
        Assert.Equal("40.00", Row(report, "category", aseo.ToString())["margin_pct"]!.GetValue<string>());
        Assert.Equal(["net", "cost", "gross_margin", "margin_pct"], report["metrics"]!.AsArray().Select(metric => metric!.GetValue<string>()));
        Assert.Equal("1100000.0000", report["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("390000.0000", report["totals"]!["gross_margin"]!.GetValue<string>());
        Assert.Equal("35.45", report["totals"]!["margin_pct"]!.GetValue<string>());
        Assert.Equal("COP", report["currency"]!.GetValue<string>());
    }

    [Fact]
    public async Task Margin_WithOnlyMarginPct_ReadsNetAndCostButOutputsOnlyWhatWasAsked()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, DateTimeOffset.UtcNow, cola, 2000m, 500m), setup.BranchId);
        await ProcessOutboxAsync();
        var today = await TodayAsync();

        var report = await ReportAsync(admin, $"margin?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=day&metrics=margin_pct,units");

        var row = report["data"]![0]!.AsObject();
        Assert.Equal(["day", "margin_pct", "units"], row.Select(property => property.Key));
        Assert.Equal("75.00", row["margin_pct"]!.GetValue<string>());
        Assert.Equal("75.00", report["totals"]!["margin_pct"]!.GetValue<string>());
        Assert.Null(report["totals"]!["net"]);
    }

    [Fact]
    public async Task Margin_WhenTheNetIsZero_HasANullPercent()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        var sale = SaleWithCost(setup.BranchId, setup.RegisterId, DateTimeOffset.UtcNow, cola, 1000m, 400m);
        await PublishAsync(sale, setup.BranchId);
        await PublishAsync(VoidedEvent(sale, DateTimeOffset.UtcNow), setup.BranchId);
        await ProcessOutboxAsync();
        var today = await TodayAsync();

        var report = await ReportAsync(admin, $"margin?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=day");

        Assert.Equal("0.0000", report["data"]![0]!["net"]!.GetValue<string>());
        Assert.Null(report["data"]![0]!["margin_pct"]);
        Assert.Null(report["totals"]!["margin_pct"]);
    }

    [Fact]
    public async Task Margin_WhenASaleIsVoidedTheNextDay_SubtractsItsCostOnTheChosenBasis()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        var today = await TodayAsync();
        var yesterday = today.AddDays(-1);
        var noon = BusinessCalendar.For("America/Bogota").StartOf(yesterday).AddHours(17);
        var voided = SaleWithCost(setup.BranchId, setup.RegisterId, noon, cola, 100000m, 60000m);
        await PublishAsync(voided, setup.BranchId);
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, noon, cola, 50000m, 20000m), setup.BranchId);
        await PublishAsync(VoidedEvent(voided, DateTimeOffset.UtcNow), setup.BranchId);
        await ProcessOutboxAsync();
        var range = $"from={yesterday:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=day&metrics=net,cost,gross_margin,margin_pct";

        var bySaleDate = await ReportAsync(admin, $"margin?{range}&basis=sale_date");
        var byAccountingDate = await ReportAsync(admin, $"margin?{range}&basis=accounting_date");

        var day = Row(bySaleDate, "day", yesterday.ToString("yyyy-MM-dd"));
        Assert.Equal("50000.0000", day["net"]!.GetValue<string>());
        Assert.Equal("20000.0000", day["cost"]!.GetValue<string>());
        Assert.Equal("30000.0000", day["gross_margin"]!.GetValue<string>());
        Assert.Equal("60.00", day["margin_pct"]!.GetValue<string>());
        Assert.DoesNotContain(bySaleDate["data"]!.AsArray(), row => row!["day"]!.GetValue<string>() == today.ToString("yyyy-MM-dd"));
        Assert.Equal("150000.0000", Row(byAccountingDate, "day", yesterday.ToString("yyyy-MM-dd"))["net"]!.GetValue<string>());
        Assert.Equal("-100000.0000", Row(byAccountingDate, "day", today.ToString("yyyy-MM-dd"))["net"]!.GetValue<string>());
        Assert.Equal("-60000.0000", Row(byAccountingDate, "day", today.ToString("yyyy-MM-dd"))["cost"]!.GetValue<string>());
        Assert.Equal("40.00", Row(byAccountingDate, "day", today.ToString("yyyy-MM-dd"))["margin_pct"]!.GetValue<string>());
        Assert.Equal("30000.0000", byAccountingDate["totals"]!["gross_margin"]!.GetValue<string>());
    }

    [Fact]
    public async Task Margin_WithInvalidParameters_ReturnsTheSalesErrors()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "TOO_MANY_DIMENSIONS"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/margin?group_by=day,cashier,branch")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "INVALID_METRIC"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/margin?metrics=net,total")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/margin?group_by=method")));
    }

    [Fact]
    public async Task Margin_WithoutTheMarginPermission_IsForbiddenEvenWithSalesRead()
    {
        await CompleteSetupAsync();
        var sales = CreateAuthenticatedClient(PermissionCodes.ReportsSalesRead);
        var margin = CreateAuthenticatedClient(Margin);

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(sales, "/api/v1/reports/margin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(margin, "/api/v1/reports/margin")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(margin, "/api/v1/reports/margin?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(NewClient(), "/api/v1/reports/margin")).StatusCode);
    }

    [Fact]
    public async Task Margin_EveryRequestIsAudited_JsonAndExportsButNotTheSalesReport()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var today = await TodayAsync();
        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        await ReportAsync(admin, $"sales?{range}");
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'reports.margin.read'"));
        await ReportAsync(admin, $"margin?{range}&group_by=branch&metrics=net,margin_pct");
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(admin, $"/api/v1/reports/margin?{range}&format=csv")).StatusCode);

        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'reports.margin.read' AND entity_type = 'report' AND entity_id = 'margin'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'report.exported' AND entity_id = 'margin'"));
        Assert.Equal(setup.AdminUserId, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'reports.margin.read' ORDER BY created_at LIMIT 1"));
        var after = JsonNode.Parse((await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'reports.margin.read' ORDER BY created_at LIMIT 1"))!)!;
        Assert.Equal("branch", after["group_by"]![0]!.GetValue<string>());
        Assert.Equal("sale_date", after["basis"]!.GetValue<string>());
    }

    [Fact]
    public async Task Margin_ForAUserOfOneBranch_OnlyShowsThatBranch()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        var otherBranch = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            "INSERT INTO organization.branches (id, code, name, status, is_main, version, created_at, updated_at) VALUES (@id, 'SUC2', 'Sucursal 2', 'ACTIVE', false, 1, now(), now())",
            ("id", otherBranch));
        var scoped = CreateBranchClient(otherBranch, Margin);
        var now = DateTimeOffset.UtcNow;
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, now, cola, 1000m, 100m), setup.BranchId);
        await PublishAsync(SaleWithCost(otherBranch, Guid.NewGuid(), now, cola, 70000m, 20000m), otherBranch);
        await ProcessOutboxAsync();
        var today = await TodayAsync();
        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        var mine = await ReportAsync(scoped, $"margin?{range}&group_by=branch");
        var everything = await ReportAsync(admin, $"margin?{range}&group_by=branch");
        var forbidden = await FailureAsync(await GetAsync(scoped, $"/api/v1/reports/margin?{range}&branch_id={setup.BranchId}"));

        Assert.Single(mine["data"]!.AsArray());
        Assert.Equal("50000.0000", mine["totals"]!["gross_margin"]!.GetValue<string>());
        Assert.Equal(2, everything["data"]!.AsArray().Count);
        Assert.Equal("70000.0000", Row(everything, "branch", otherBranch.ToString())["net"]!.GetValue<string>());
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), forbidden);
    }

    [Fact]
    public async Task Margin_Csv_HasSpanishTitlesAndANumericPercent()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), cola, 1000000m, 650000m, 10m), setup.BranchId);
        await ProcessOutboxAsync();

        var response = await GetAsync(admin, "/api/v1/reports/margin?from=2026-03-10&to=2026-03-10&format=csv");
        var content = await response.Content.ReadAsByteArrayAsync();
        var lines = Encoding.UTF8.GetString(content, 3, content.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("margin_", response.Content.Headers.ContentDisposition!.FileName);
        Assert.Equal("Categoría,Neto (COP),Costo (COP),Margen bruto (COP),Margen %", lines[0]);
        Assert.Equal("Bebidas,1000000,650000,350000,35", lines[1]);
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public async Task Margin_Pdf_IsGenerated()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var response = await GetAsync(admin, "/api/v1/reports/margin?format=pdf");

        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Margin_Definition_RebuildsTheReportForTheExportWorker()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, cola, _) = await CatalogAsync(admin);
        await PublishAsync(SaleWithCost(setup.BranchId, setup.RegisterId, new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), cola, 1000m, 250m), setup.BranchId);
        await ProcessOutboxAsync();
        var parameters = new ReportParameters(ReportKind.Margin, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10), ["category"], ["net", "margin_pct"], null, SalesBasis.SaleDate, "admin", null);

        var table = await WithScopeAsync(sp => WithActor(sp, setup.AdminUserId).GetServices<IReportDefinition>().Single(definition => definition.Name == "margin").BuildAsync(parameters.ToJson()));

        Assert.True(table.IsSuccess, table.IsFailure ? table.Error.Detail : null);
        Assert.Equal("Margen", table.Value.Title);
        Assert.Equal(["Categoría", "Neto (COP)", "Margen %"], table.Value.Columns.Select(column => column.DisplayHeader));
        Assert.Equal(75m, table.Value.Rows[0][2]);
    }

    private static IServiceProvider WithActor(IServiceProvider sp, Guid userId)
    {
        ((IActorImpersonation)sp.GetRequiredService<ICurrentActor>()).ActAs(userId, null);
        return sp;
    }

    private async Task<(HttpClient Client, Guid UserId, Guid JobId)> QueueMarginJobAsync()
    {
        await CompleteSetupAsync();
        var userId = Guid.CreateVersion7();
        var client = CreateAuthenticatedClient(userId, Margin, "reports.export");
        var today = await TodayAsync();
        var accepted = await GetAsync(client, $"/api/v1/reports/margin?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&format=csv");
        var body = await OkAsync(accepted, HttpStatusCode.Accepted);
        return (client, userId, body["job_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Margin_Audit_RecordsTheCoveredBranches()
    {
        var setup = await CompleteSetupAsync();
        var scoped = CreateBranchClient(setup.BranchId, Margin);
        var today = await TodayAsync();

        await ReportAsync(scoped, $"margin?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}");

        var after = JsonNode.Parse((await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'reports.margin.read' LIMIT 1"))!)!;
        Assert.Equal(setup.BranchId, after["branch_ids"]![0]!.GetValue<Guid>());
        Assert.Null(after["branch_id"]);
    }

    [Fact]
    public async Task MarginJob_WhenTheCreatorLosesTheMarginPermissionBeforeTheWorkerRuns_Fails()
    {
        using var _ = LowerSyncExportLimit();
        var (client, userId, jobId) = await QueueMarginJobAsync();
        await RevokePermissionAsync(userId, Margin);

        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());

        Assert.Equal("FAILED", await ScalarAsync<string>("SELECT status FROM reporting.export_jobs WHERE id = @id", ("id", jobId)));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}")).StatusCode);
    }

    [Fact]
    public async Task MarginJob_AfterTheCreatorLosesThePermission_CannotBeReadOrDownloaded()
    {
        using var _ = LowerSyncExportLimit();
        var (client, userId, jobId) = await QueueMarginJobAsync();
        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
        Assert.Equal("COMPLETED", (await OkAsync(await GetAsync(client, $"/api/v1/exports/{jobId}")))["status"]!.GetValue<string>());
        await RevokePermissionAsync(userId, Margin);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, $"/api/v1/exports/{jobId}/download")).StatusCode);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'reports.margin.read' AND after::text LIKE '%download%'"));
    }

    [Fact]
    public async Task MarginJob_Download_IsAuditedAsAMarginRead()
    {
        using var _ = LowerSyncExportLimit();
        var (client, userId, jobId) = await QueueMarginJobAsync();
        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());

        var download = await GetAsync(client, $"/api/v1/exports/{jobId}/download");

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        var after = JsonNode.Parse((await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'reports.margin.read' AND after::text LIKE '%download%'"))!)!;
        Assert.Equal(jobId, after["job_id"]!.GetValue<Guid>());
        Assert.Equal("download", after["delivered"]!.GetValue<string>());
        Assert.Equal(userId, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'reports.margin.read' AND after::text LIKE '%download%'"));
    }
    [Fact]
    public async Task MarginJob_RetiredWhileTheWorkerBuildsIt_StaysFailedAndItsFileIsDiscarded()
    {
        using var _ = LowerSyncExportLimit();
        var (_, _, jobId) = await QueueMarginJobAsync();
        var assetsBefore = await ScalarAsync<long>("SELECT count(*) FROM platform.assets");
        using var factory = Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IExportBundleDefinition>(_ => new RetiringDefinition(Fixture.ConnectionString, jobId))));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync();
        }

        Assert.Equal("FAILED", await ScalarAsync<string>("SELECT status FROM reporting.export_jobs WHERE id = @id", ("id", jobId)));
        Assert.Null(await ScalarAsync<Guid?>("SELECT asset_id FROM reporting.export_jobs WHERE id = @id", ("id", jobId)));
        Assert.Equal(assetsBefore, await ScalarAsync<long>("SELECT count(*) FROM platform.assets"));
    }

    // Stands in for the margin definition and runs the documented retirement statement while the job is being built.
    private sealed class RetiringDefinition(string connectionString, Guid jobId) : IExportBundleDefinition
    {
        public string Name => "margin";

        public async Task<ExportBundle> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                "UPDATE reporting.export_jobs SET status = 'FAILED', error = 'retired before rollback' WHERE id = @id AND status IN ('PENDING', 'PROCESSING')",
                connection);
            command.Parameters.AddWithValue("id", jobId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new ExportBundle(new ExportedFile("a;b\n"u8.ToArray(), "text/csv", "margin.csv"), 1);
        }
    }
}
