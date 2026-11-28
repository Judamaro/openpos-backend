// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>REP-02: CSV and PDF exports (synchronous up to 10,000 rows), export jobs above it, expiry, permissions and audit; also the CAJ-03 reports.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReportingExportTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private const int BigReportRows = 10_005;

    private static async Task<byte[]> BytesAsync(HttpResponseMessage response)
    {
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadAsByteArrayAsync();
    }

    private static string[] CsvLines(byte[] content)
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, content[..3]);
        return Encoding.UTF8.GetString(content, 3, content.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private async Task<DateOnly> SeedBigReportAsync(Guid branchId)
    {
        var day = new DateOnly(2026, 1, 15);
        await ExecuteSqlAsync(
            """
            INSERT INTO reporting.sales_daily_facts (date, branch_id, register_id, cashier_id, variant_id, category_id, units, gross, discounts, net, tax, total, cost, sales_count, category_sales_count, variant_sales_count)
            SELECT @day, @branch, @register, @cashier, gen_random_uuid(), '00000000-0000-0000-0000-000000000000', 1, 1000, 0, 1000, 0, 1000, 400, 1, 1, 1
              FROM generate_series(1, @rows)
            """,
            ("day", day),
            ("branch", branchId),
            ("register", Guid.NewGuid()),
            ("cashier", Guid.NewGuid()),
            ("rows", BigReportRows));
        return day;
    }

    [Fact]
    public async Task Csv_IsUtf8WithBomWithTheCurrencyInMoneyHeadersAndTheChosenDelimiter()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), 1234567.5m), setup.BranchId);
        await ProcessOutboxAsync();

        var response = await GetAsync(admin, "/api/v1/reports/sales?from=2026-03-10&to=2026-03-10&group_by=day&metrics=sales_count,net&format=csv&delimiter=semicolon");
        var lines = CsvLines(await BytesAsync(response));

        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("Día;Ventas;Neto (COP)", lines[0]);
        Assert.Equal("2026-03-10;1;1234568", lines[1]);
        Assert.DoesNotContain(",", lines[1]);
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public async Task Csv_WithTheDefaultDelimiter_UsesCommasAndNamesEntities()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), 1000m), setup.BranchId);
        await ProcessOutboxAsync();

        var lines = CsvLines(await BytesAsync(await GetAsync(admin, "/api/v1/reports/sales?from=2026-03-10&to=2026-03-10&group_by=branch&metrics=net,total&format=csv")));

        Assert.Equal("Sucursal,Neto (COP),Total (COP)", lines[0]);
        Assert.StartsWith("Sucursal principal,1000,1000", lines[1]);
    }

    [Fact]
    public async Task Pdf_IsGeneratedForLetterAndA4()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), 1000m), setup.BranchId);
        await ProcessOutboxAsync();

        var letter = await GetAsync(admin, "/api/v1/reports/payments?from=2026-03-10&to=2026-03-10&format=pdf&page_size=letter");
        var a4 = await GetAsync(admin, "/api/v1/reports/payments?from=2026-03-10&to=2026-03-10&format=pdf");
        var letterBytes = await BytesAsync(letter);
        var a4Bytes = await BytesAsync(a4);

        Assert.Equal("application/pdf", letter.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(letterBytes, 0, 4));
        Assert.Contains("/MediaBox", Encoding.Latin1.GetString(letterBytes));
        Assert.Contains("612", Encoding.Latin1.GetString(letterBytes));
        Assert.Contains("595", Encoding.Latin1.GetString(a4Bytes));
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(admin, "/api/v1/reports/sales?format=xml")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(admin, "/api/v1/reports/sales?format=csv&delimiter=colon")).StatusCode);
    }

    [Fact]
    public async Task Export_WithoutTheExportPermission_IsForbiddenButJsonStillWorks()
    {
        await CompleteSetupAsync();
        var reader = CreateAuthenticatedClient("reports.sales.read");

        var json = await GetAsync(reader, "/api/v1/reports/sales");
        var csv = await GetAsync(reader, "/api/v1/reports/sales?format=csv");

        Assert.Equal(HttpStatusCode.OK, json.StatusCode);
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), await FailureAsync(csv));
        Assert.Equal(0, await AuditCountAsync("report.exported"));
    }

    [Fact]
    public async Task Export_Always_IsAudited()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        await BytesAsync(await GetAsync(admin, "/api/v1/reports/sales?format=csv"));
        await BytesAsync(await GetAsync(admin, "/api/v1/reports/payments?format=pdf"));

        Assert.Equal(2, await AuditCountAsync("report.exported"));
        var after = await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'report.exported' AND entity_id = 'sales'");
        Assert.Contains("CSV", after);
        Assert.Equal((await CompleteSetupAsync()).AdminUserId, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'report.exported' AND entity_id = 'sales'"));
    }

    [Fact]
    public async Task Export_OfMoreThanTenThousandRows_RunsAsAJobAndProducesTheWholeFile()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var day = await SeedBigReportAsync(setup.BranchId);
        var url = $"/api/v1/reports/sales?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&group_by=variant&metrics=units,net&format=csv";

        var accepted = await GetAsync(admin, url);
        var body = await OkAsync(accepted, HttpStatusCode.Accepted);
        var jobId = body["job_id"]!.GetValue<Guid>();
        var pending = await OkAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}"));
        var early = await FailureAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}/download"));
        var handled = await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
        var done = await OkAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}"));
        var download = await GetAsync(admin, $"/api/v1/exports/{jobId}/download");
        var lines = CsvLines(await BytesAsync(download));

        Assert.Equal("PENDING", body["status"]!.GetValue<string>());
        Assert.Equal($"/api/v1/exports/{jobId}", accepted.Headers.Location!.ToString());
        Assert.Equal("PENDING", pending["status"]!.GetValue<string>());
        Assert.Equal((HttpStatusCode.Conflict, "EXPORT_NOT_READY"), early);
        Assert.Equal(1, handled);
        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(BigReportRows, done["row_count"]!.GetValue<int>());
        Assert.Equal($"/api/v1/exports/{jobId}/download", done["download_url"]!.GetValue<string>());
        Assert.Equal(BigReportRows + 1, lines.Length);
        Assert.Equal("Producto,Unidades,Neto (COP)", lines[0]);
        Assert.Equal(1, await OutboxCountAsync("export.completed"));
        Assert.Equal(1, await AuditCountAsync("report.exported"));
        Assert.Contains(jobId.ToString(), await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'report.exported'"));
        var expires = done["expires_at"]!.GetValue<DateTimeOffset>();
        Assert.InRange((expires - DateTimeOffset.UtcNow).TotalHours, 23.9, 24.1);
    }

    [Fact]
    public async Task ExportJob_IsOnlyVisibleToItsRequesterAndExpiresAfterTwentyFourHours()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var day = await SeedBigReportAsync(setup.BranchId);
        var body = await OkAsync(await GetAsync(admin, $"/api/v1/reports/sales?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&group_by=variant&metrics=net&format=pdf"), HttpStatusCode.Accepted);
        var jobId = body["job_id"]!.GetValue<Guid>();
        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
        var other = CreateAuthenticatedClient("reports.export");

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(other, $"/api/v1/exports/{jobId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(other, $"/api/v1/exports/{jobId}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/exports/{Guid.NewGuid()}")).StatusCode);
        var pdf = await BytesAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}/download"));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));

        await ExecuteSqlAsync("UPDATE reporting.export_jobs SET expires_at = now() - interval '1 minute'");
        var expired = await FailureAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}/download"));
        var status = await OkAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}"));
        var expiredCount = await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ExpireAsync());

        Assert.Equal((HttpStatusCode.Gone, "EXPORT_EXPIRED"), expired);
        Assert.Equal("EXPIRED", status["status"]!.GetValue<string>());
        Assert.Null(status["download_url"]);
        Assert.Equal(1, expiredCount);
        Assert.Equal(0, await CountAsync("platform.assets"));
        Assert.Equal((HttpStatusCode.Gone, "EXPORT_EXPIRED"), await FailureAsync(await GetAsync(admin, $"/api/v1/exports/{jobId}/download")));
    }

    [Fact]
    public async Task ExportJob_WhenTheReportCannotBeBuilt_Fails()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var day = await SeedBigReportAsync(setup.BranchId);
        var body = await OkAsync(await GetAsync(admin, $"/api/v1/reports/sales?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&group_by=variant&metrics=net&format=csv"), HttpStatusCode.Accepted);
        await ExecuteSqlAsync("UPDATE reporting.export_jobs SET report = 'nonexistent'");

        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());

        var status = await OkAsync(await GetAsync(admin, $"/api/v1/exports/{body["job_id"]!.GetValue<Guid>()}"));
        Assert.Equal("FAILED", status["status"]!.GetValue<string>());
        Assert.Contains("nonexistent", status["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task CashDifferences_AboveTheSynchronousLimit_AlsoRunAsAJob()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var till = await OpenTillAsync();
        await CloseSessionAsync(till.Client, till.SessionId, "99000.0000", floatLeft: "99000.0000");
        var today = await TodayAsync();
        var options = Services.GetRequiredService<IOptions<ReportingOptions>>().Value;
        options.SyncExportMaxRows = 0;
        try
        {
            var accepted = await OkAsync(await GetAsync(admin, $"/api/v1/reports/cash-differences?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&format=csv"), HttpStatusCode.Accepted);
            await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
            var lines = CsvLines(await BytesAsync(await GetAsync(admin, $"/api/v1/exports/{accepted["job_id"]!.GetValue<Guid>()}/download")));

            Assert.Equal(2, lines.Length);
            Assert.Contains("Diferencia (COP)", lines[0]);
            Assert.Contains("-1000", lines[1]);
            Assert.Equal(setup.AdminUserId, await ScalarAsync<Guid>("SELECT created_by FROM reporting.export_jobs"));
        }
        finally
        {
            options.SyncExportMaxRows = 10_000;
        }
    }

    [Fact]
    public async Task CashDifferences_Csv_IsStillSynchronousAndAudited()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var today = await TodayAsync();

        var lines = CsvLines(await BytesAsync(await GetAsync(admin, $"/api/v1/reports/cash-differences/by-cashier?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&format=csv&delimiter=pipe")));

        Assert.Equal("Cajero|Sesiones|Sobrantes (COP)|Faltantes (COP)|Neto (COP)|Sesiones fuera de tolerancia|Anulaciones autorizadas", lines[0]);
        Assert.Equal(1, await AuditCountAsync("report.exported"));
    }
}
