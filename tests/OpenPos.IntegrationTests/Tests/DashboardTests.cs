// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>REP-03: the dashboard (today read live from Sales, earlier days from the facts, 60-second cache, permissions, scope).</summary>
[Collection(ApiCollection.Name)]
public sealed class DashboardTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private async Task<JsonNode> DashboardAsync(HttpClient client, string query = "") => await OkAsync(await GetAsync(client, "/api/v1/dashboard" + query));

    [Fact]
    public async Task Dashboard_WithTwentyPercentMoreThanLastWeek_ShowsTheComparison()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Televisor", "1200000.0000");
        var today = await TodayAsync();
        await SeedSalesFactAsync(till.BranchId, today.AddDays(-7), 1000000m, 1000000m);
        await CashSaleAsync(till, product, 1200000m);

        var dashboard = await DashboardAsync(admin);

        Assert.Equal("today", dashboard["period"]!.GetValue<string>());
        Assert.Equal("1200000.0000", dashboard["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal(1, dashboard["kpis"]!["sales_count"]!.GetValue<int>());
        Assert.Equal("1200000.0000", dashboard["kpis"]!["avg_ticket"]!.GetValue<string>());
        Assert.Equal("1.000", dashboard["kpis"]!["units"]!.GetValue<string>());
        Assert.Equal("1000000.0000", dashboard["comparison"]!["net_sales"]!.GetValue<string>());
        Assert.Equal("20.00", dashboard["comparison"]!["net_sales_change_pct"]!.GetValue<string>());
        Assert.Equal(today.AddDays(-7).ToString("yyyy-MM-dd"), dashboard["comparison"]!["from"]!.GetValue<string>());
        Assert.Equal("COP", dashboard["currency"]!.GetValue<string>());
    }

    [Fact]
    public async Task Dashboard_TodayIncludesTheLastSaleEvenBeforeTheWorkerProjectsIt()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "5000.0000");
        await CashSaleAsync(till, product, 5000m);
        Assert.Equal(0, await CountAsync("reporting.sales_daily_facts"));

        var dashboard = await DashboardAsync(admin);

        Assert.Equal("5000.0000", dashboard["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Single(dashboard["sales_by_hour"]!.AsArray());
        Assert.Equal(1, dashboard["sales_by_hour"]![0]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Dashboard_ForASevenDayPeriod_AddsThePastFactsToTodaysLiveSales()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "5000.0000");
        var today = await TodayAsync();
        await SeedSalesFactAsync(till.BranchId, today.AddDays(-2), 300000m, 300000m, 3);
        await SeedSalesFactAsync(till.BranchId, today.AddDays(-30), 999999m, 999999m);
        await CashSaleAsync(till, product, 5000m);

        var week = await DashboardAsync(admin, "?period=7d");
        var month = await DashboardAsync(admin, "?period=30d");

        Assert.Equal("305000.0000", week["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal(4, week["kpis"]!["sales_count"]!.GetValue<int>());
        Assert.Equal(today.AddDays(-6).ToString("yyyy-MM-dd"), week["from"]!.GetValue<string>());
        Assert.Equal("305000.0000", month["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Single(week["sales_by_hour"]!.AsArray());
    }

    [Fact]
    public async Task Dashboard_ShowsTopProductsPaymentMixRegistersAlertsAndCashDifferences()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var coffee = await PlainProductAsync("Café", "3000.0000");
        var tea = await PlainProductAsync("Té", "2000.0000");
        await CashSaleAsync(till, coffee, 3000m, 2m);
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, tea), CardPayment("2000.0000"));
        var (stocked, branchId, _) = await TrackedProductAsync("Paraguas", "9000.0000", "3");
        await ExecuteSqlAsync("INSERT INTO inventory.stock_alerts (id, branch_id, variant_id, threshold, on_hand_at_trigger, status, triggered_at, created_at, updated_at) VALUES (gen_random_uuid(), @b, @v, 5, 3, 'ACTIVE', now(), now(), now())", ("b", branchId), ("v", stocked.VariantId));

        var dashboard = await DashboardAsync(admin);

        var top = dashboard["top_products"]!.AsArray();
        Assert.Equal(coffee.VariantId, top[0]!["variant_id"]!.GetValue<Guid>());
        Assert.Equal("6000.0000", top[0]!["net_sales"]!.GetValue<string>());
        Assert.Equal("Café", top[0]!["name"]!.GetValue<string>());
        Assert.Equal(2, top.Count);
        var mix = dashboard["payment_mix"]!.AsArray();
        Assert.Equal(2, mix.Count);
        Assert.Equal("75.00", mix.Single(item => item!["method_id"]!.GetValue<Guid>() == PaymentMethodIds.Cash)!["share_pct"]!.GetValue<string>());
        Assert.Equal(1, dashboard["open_registers"]!["count"]!.GetValue<int>());
        Assert.Equal(till.RegisterId, dashboard["open_registers"]!["items"]![0]!["register_id"]!.GetValue<Guid>());
        Assert.Equal(1, dashboard["active_stock_alerts"]!.GetValue<int>());
        Assert.Equal(0, dashboard["cash_differences_week"]!["sessions"]!.GetValue<int>());
    }

    [Fact]
    public async Task Dashboard_CashDifferencesOfTheWeek_AddUpClosedSessions()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CloseSessionAsync(till.Client, till.SessionId, "98500.0000", floatLeft: "98500.0000");

        var dashboard = await DashboardAsync(admin);

        Assert.Equal(1, dashboard["cash_differences_week"]!["sessions"]!.GetValue<int>());
        Assert.Equal("-1500.0000", dashboard["cash_differences_week"]!["shortage_total"]!.GetValue<string>());
        Assert.Equal(0, dashboard["cash_differences_week"]!["out_of_tolerance_sessions"]!.GetValue<int>());
        Assert.Equal(0, dashboard["open_registers"]!["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Dashboard_ExcludesVoidedSalesAndShowsTheMarginOnlyWithItsPermission()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "5000.0000");
        await CashSaleAsync(till, product, 5000m);
        var voided = await CashSaleAsync(till, product, 5000m);
        await OkAsync(await TryVoidAsync(admin, voided));
        var withoutMargin = CreateAuthenticatedClient("reports.dashboard.read");
        var withMargin = CreateAuthenticatedClient("reports.dashboard.read", "reports.margin.read");

        var plain = await DashboardAsync(withoutMargin);
        var margin = await DashboardAsync(withMargin);

        Assert.Equal(1, plain["kpis"]!["sales_count"]!.GetValue<int>());
        Assert.Equal("5000.0000", plain["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Null(plain["margin"]);
        Assert.Equal("1000.0000", margin["margin"]!["cost"]!.GetValue<string>());
        Assert.Equal("4000.0000", margin["margin"]!["gross_margin"]!.GetValue<string>());
        Assert.Equal("80.00", margin["margin"]!["margin_pct"]!.GetValue<string>());
    }

    [Fact]
    public async Task Dashboard_IsCachedForSixtySecondsPerPermissionSet()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "5000.0000");
        await CashSaleAsync(till, product, 5000m);
        var first = await DashboardAsync(admin);
        await CashSaleAsync(till, product, 5000m);

        var cached = await DashboardAsync(admin);
        Clock.Advance(TimeSpan.FromSeconds(61));
        var fresh = await DashboardAsync(admin);

        Assert.Equal(1, first["kpis"]!["sales_count"]!.GetValue<int>());
        Assert.Equal(1, cached["kpis"]!["sales_count"]!.GetValue<int>());
        Assert.Equal(first["generated_at"]!.GetValue<string>(), cached["generated_at"]!.GetValue<string>());
        Assert.Equal(2, fresh["kpis"]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Dashboard_RespectsTheBranchScopeAndValidatesTheQuery()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var otherBranch = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            "INSERT INTO organization.branches (id, code, name, status, is_main, version, created_at, updated_at) VALUES (@id, 'SUC2', 'Sucursal 2', 'ACTIVE', false, 1, now(), now())",
            ("id", otherBranch));
        var manager = await CreateUserAsync("supervisor", "gerente2");
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/users/{manager.Id}/roles", new { roles = new[] { new { role_code = "supervisor", branch_id = (Guid?)otherBranch } } }, $"/api/v1/users/{manager.Id}")).StatusCode);
        var login = await NewClient().PostAsJsonAsync("/api/v1/auth/login", new { username = manager.Username, password = manager.Password, branch_id = otherBranch }, Json);
        var scoped = NewClient();
        scoped.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await OkAsync(login))["access_token"]!.GetValue<string>());
        var today = await TodayAsync();
        await SeedSalesFactAsync(setup.BranchId, today.AddDays(-1), 1000m, 1000m);
        await SeedSalesFactAsync(otherBranch, today.AddDays(-1), 7000m, 7000m);

        var all = await DashboardAsync(admin, "?period=7d");
        var mine = await DashboardAsync(scoped, "?period=7d");

        Assert.Equal("8000.0000", all["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal("7000.0000", mine["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), await FailureAsync(await GetAsync(scoped, $"/api/v1/dashboard?branch_id={setup.BranchId}")));
        Assert.Equal("1000.0000", (await DashboardAsync(admin, $"?period=7d&branch_id={setup.BranchId}"))["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/dashboard?period=year")));
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync((await CreateCashierClientAsync()).Client, "/api/v1/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Dashboard_MonthToDate_StartsOnTheFirstOfTheMonth()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var today = await TodayAsync();
        await SeedSalesFactAsync(setup.BranchId, new DateOnly(today.Year, today.Month, 1).AddDays(-1), 500m, 500m);

        var dashboard = await DashboardAsync(admin, "?period=mtd");

        Assert.Equal(new DateOnly(today.Year, today.Month, 1).ToString("yyyy-MM-dd"), dashboard["from"]!.GetValue<string>());
        Assert.Equal("0.0000", dashboard["kpis"]!["net_sales"]!.GetValue<string>());
        Assert.Equal(today.ToString("yyyy-MM-dd"), dashboard["to"]!.GetValue<string>());
    }
}
