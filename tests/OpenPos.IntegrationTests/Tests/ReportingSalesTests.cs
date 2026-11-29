// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>REP-01: the sales and payments reports over the daily facts, projected from sale.completed / sale.voided through the outbox.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReportingSalesTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private async Task<(Till Till, Product Product, HttpClient Admin, DateOnly Today)> ScenarioAsync(string price = "10000.0000")
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", price);
        return (till, product, admin, await TodayAsync());
    }

    [Fact]
    public async Task SalesReport_AfterVoidingOneOfThreeSales_CountsTwoAndTwentyThousand()
    {
        var (till, product, admin, today) = await ScenarioAsync();
        var first = await CashSaleAsync(till, product, 10000m);
        await CashSaleAsync(till, product, 10000m);
        await CashSaleAsync(till, product, 10000m);
        await OkAsync(await TryVoidAsync(admin, first));
        await ProcessOutboxAsync();

        var report = await ReportAsync(admin, $"sales?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=day&metrics=sales_count,total,net,voids_count,voids_amount");

        var row = Row(report, "day", today.ToString("yyyy-MM-dd"));
        Assert.Equal(2, row["sales_count"]!.GetValue<int>());
        Assert.Equal("20000.0000", row["total"]!.GetValue<string>());
        Assert.Equal("20000.0000", row["net"]!.GetValue<string>());
        Assert.Equal(1, row["voids_count"]!.GetValue<int>());
        Assert.Equal("10000.0000", row["voids_amount"]!.GetValue<string>());
        Assert.Equal("COP", report["currency"]!.GetValue<string>());
        Assert.Equal("sale_date", report["basis"]!.GetValue<string>());
        Assert.Equal(2, report["totals"]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task SalesReport_ByCashier_SplitsAnaAndLuis()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var ana = await CreateUserAsync("cajero", "ana");
        var luis = await CreateUserAsync("cajero", "luis");
        var now = DateTimeOffset.UtcNow;
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, ana.Id, now, 300000m), setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, ana.Id, now, 200000m), setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, luis.Id, now, 300000m), setup.BranchId);
        await ProcessOutboxAsync();
        var today = await TodayAsync();

        var report = await ReportAsync(admin, $"sales?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=cashier&metrics=net,tax,total,sales_count");

        Assert.Equal("500000.0000", Row(report, "cashier", ana.Id.ToString())["net"]!.GetValue<string>());
        Assert.Equal(2, Row(report, "cashier", ana.Id.ToString())["sales_count"]!.GetValue<int>());
        Assert.Equal("300000.0000", Row(report, "cashier", luis.Id.ToString())["net"]!.GetValue<string>());
        Assert.Contains("ana", Row(report, "cashier", ana.Id.ToString())["cashier_name"]!.GetValue<string>());
        Assert.Equal("800000.0000", report["totals"]!["total"]!.GetValue<string>());
    }

    [Fact]
    public async Task SalesReport_WhenYesterdaysSaleIsVoidedToday_SubtractsOnTheChosenBasis()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var today = await TodayAsync();
        var yesterday = today.AddDays(-1);
        var noon = BusinessCalendar.For("America/Bogota").StartOf(yesterday).AddHours(17);
        var cashier = Guid.NewGuid();
        var voided = CompletedEvent(setup.BranchId, setup.RegisterId, cashier, noon, 10000m);
        await PublishAsync(voided, setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, noon, 5000m), setup.BranchId);
        await PublishAsync(VoidedEvent(voided, DateTimeOffset.UtcNow), setup.BranchId);
        await ProcessOutboxAsync();
        var range = $"from={yesterday:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=day&metrics=sales_count,total";

        var bySaleDate = await ReportAsync(admin, $"sales?{range}&basis=sale_date");
        var byAccountingDate = await ReportAsync(admin, $"sales?{range}&basis=accounting_date");

        Assert.Equal("5000.0000", Row(bySaleDate, "day", yesterday.ToString("yyyy-MM-dd"))["total"]!.GetValue<string>());
        Assert.Equal(1, Row(bySaleDate, "day", yesterday.ToString("yyyy-MM-dd"))["sales_count"]!.GetValue<int>());
        Assert.DoesNotContain(bySaleDate["data"]!.AsArray(), row => row!["day"]!.GetValue<string>() == today.ToString("yyyy-MM-dd"));
        Assert.Equal("15000.0000", Row(byAccountingDate, "day", yesterday.ToString("yyyy-MM-dd"))["total"]!.GetValue<string>());
        Assert.Equal(2, Row(byAccountingDate, "day", yesterday.ToString("yyyy-MM-dd"))["sales_count"]!.GetValue<int>());
        Assert.Equal("-10000.0000", Row(byAccountingDate, "day", today.ToString("yyyy-MM-dd"))["total"]!.GetValue<string>());
        Assert.Equal(-1, Row(byAccountingDate, "day", today.ToString("yyyy-MM-dd"))["sales_count"]!.GetValue<int>());
        Assert.Equal("5000.0000", byAccountingDate["totals"]!["total"]!.GetValue<string>());
    }

    [Fact]
    public async Task SalesReport_AroundMidnightInBogota_AssignsEachSaleToItsLocalDay()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = Guid.NewGuid();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, new DateTimeOffset(2026, 3, 10, 4, 59, 59, TimeSpan.Zero), 1000m), setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, new DateTimeOffset(2026, 3, 10, 5, 0, 0, TimeSpan.Zero), 2000m), setup.BranchId);
        await ProcessOutboxAsync();

        var report = await ReportAsync(admin, "sales?from=2026-03-09&to=2026-03-10&group_by=day&metrics=net");

        Assert.Equal("1000.0000", Row(report, "day", "2026-03-09")["net"]!.GetValue<string>());
        Assert.Equal("2000.0000", Row(report, "day", "2026-03-10")["net"]!.GetValue<string>());
    }

    [Fact]
    public async Task SalesReport_GroupedByWeekAndMonth_UsesIsoWeeksAndCalendarMonths()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = Guid.NewGuid();
        foreach (var (day, net) in new[] { (new DateTimeOffset(2026, 3, 9, 18, 0, 0, TimeSpan.Zero), 100m), (new DateTimeOffset(2026, 3, 15, 18, 0, 0, TimeSpan.Zero), 200m), (new DateTimeOffset(2026, 3, 16, 18, 0, 0, TimeSpan.Zero), 400m), (new DateTimeOffset(2026, 4, 2, 18, 0, 0, TimeSpan.Zero), 800m) })
        {
            await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, day, net), setup.BranchId);
        }

        await ProcessOutboxAsync();

        var weeks = await ReportAsync(admin, "sales?from=2026-03-01&to=2026-04-30&group_by=week&metrics=net");
        var months = await ReportAsync(admin, "sales?from=2026-03-01&to=2026-04-30&group_by=month&metrics=net");

        Assert.Equal("300.0000", Row(weeks, "week", "2026-03-09")["net"]!.GetValue<string>());
        Assert.Equal("400.0000", Row(weeks, "week", "2026-03-16")["net"]!.GetValue<string>());
        Assert.Equal("700.0000", Row(months, "month", "2026-03-01")["net"]!.GetValue<string>());
        Assert.Equal("800.0000", Row(months, "month", "2026-04-01")["net"]!.GetValue<string>());
    }

    [Fact]
    public async Task SalesReport_ByCategoryAndVariant_CountsTicketsExactly()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var category = await CreateCategoryAsync(admin, "Bebidas");
        var coffee = await NewProductAsync("Café", "3000.0000", category["id"]!.GetValue<Guid>());
        var tea = await NewProductAsync("Té", "2000.0000", category["id"]!.GetValue<Guid>());
        await ExecuteSqlAsync("UPDATE catalog.products SET track_stock = false");
        var sale = await NewSaleAsync(till.Client);
        sale = await AddAsync(till.Client, sale, coffee);
        sale = await AddAsync(till.Client, sale, tea);
        await CompleteAsync(till.Client, sale, CashPayment("5000.0000"));
        await ProcessOutboxAsync();
        var today = await TodayAsync();
        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        var byCategory = await ReportAsync(admin, $"sales?{range}&group_by=category&metrics=sales_count,units,net");
        var byVariant = await ReportAsync(admin, $"sales?{range}&group_by=variant&metrics=sales_count,net");
        var byDayAndCategory = await ReportAsync(admin, $"sales?{range}&group_by=day,category&metrics=sales_count");

        Assert.Single(byCategory["data"]!.AsArray());
        Assert.Equal(1, byCategory["data"]![0]!["sales_count"]!.GetValue<int>());
        Assert.Equal("2.000", byCategory["data"]![0]!["units"]!.GetValue<string>());
        Assert.Equal("Bebidas", byCategory["data"]![0]!["category_name"]!.GetValue<string>());
        Assert.Equal(2, byVariant["data"]!.AsArray().Count);
        Assert.Equal("3000.0000", Row(byVariant, "variant", coffee.VariantId.ToString())["net"]!.GetValue<string>());
        Assert.Contains("Té", Row(byVariant, "variant", tea.VariantId.ToString())["variant_name"]!.GetValue<string>());
        Assert.Equal(1, byDayAndCategory["data"]![0]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task PaymentsReport_ByMethod_ReportsWhatWasCollectedNetOfVoids()
    {
        var (till, product, admin, today) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m);
        var voided = await CashSaleAsync(till, product, 10000m);
        var card = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CardPayment("10000.0000"));
        await OkAsync(await TryVoidAsync(admin, voided));
        await ProcessOutboxAsync();

        var report = await ReportAsync(admin, $"payments?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&group_by=method&metrics=amount,count,refunded_amount");

        Assert.Equal("10000.0000", Row(report, "method", PaymentMethodIds.Cash.ToString())["amount"]!.GetValue<string>());
        Assert.Equal(1, Row(report, "method", PaymentMethodIds.Cash.ToString())["count"]!.GetValue<int>());
        Assert.Equal("10000.0000", Row(report, "method", PaymentMethodIds.Cash.ToString())["refunded_amount"]!.GetValue<string>());
        Assert.Equal("10000.0000", Row(report, "method", PaymentMethodIds.Card.ToString())["amount"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(Row(report, "method", PaymentMethodIds.Card.ToString())["method_name"]!.GetValue<string>()));
        Assert.Equal("20000.0000", report["totals"]!["amount"]!.GetValue<string>());
        Assert.Equal("COMPLETED", card["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task SalesReport_WithInvalidParameters_ReturnsTheSpecErrors()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "TOO_MANY_DIMENSIONS"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?group_by=day,cashier,branch")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "INVALID_METRIC"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?metrics=net,profit")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DATE_RANGE_TOO_LARGE"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?from=2025-01-01&to=2026-03-01")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?group_by=method")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?basis=whenever")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/sales?from=2026-03-10&to=2026-03-01")));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, "/api/v1/reports/payments?group_by=variant")));
    }

    [Fact]
    public async Task SalesReport_AtTheLimitOf366Days_IsAccepted()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var response = await GetAsync(admin, "/api/v1/reports/sales?from=2025-03-01&to=2026-03-01");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SalesReport_RequiresTheReportPermission()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, "/api/v1/reports/sales")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, "/api/v1/reports/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(NewClient(), "/api/v1/reports/sales")).StatusCode);
    }

    [Fact]
    public async Task SalesReport_ForAUserOfOneBranch_OnlyShowsThatBranch()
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
        var now = DateTimeOffset.UtcNow;
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), now, 1000m), setup.BranchId);
        await PublishAsync(CompletedEvent(otherBranch, Guid.NewGuid(), Guid.NewGuid(), now, 70000m), otherBranch);
        await ProcessOutboxAsync();
        var today = await TodayAsync();
        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        var mine = await ReportAsync(scoped, $"sales?{range}&group_by=branch&metrics=net");
        var everything = await ReportAsync(admin, $"sales?{range}&group_by=branch&metrics=net");
        var forbidden = await FailureAsync(await GetAsync(scoped, $"/api/v1/reports/sales?{range}&branch_id={setup.BranchId}"));

        Assert.Single(mine["data"]!.AsArray());
        Assert.Equal("70000.0000", mine["totals"]!["net"]!.GetValue<string>());
        Assert.Equal(otherBranch.ToString(), mine["data"]![0]!["branch"]!.GetValue<string>());
        Assert.Equal(2, everything["data"]!.AsArray().Count);
        Assert.Equal("71000.0000", everything["totals"]!["net"]!.GetValue<string>());
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), forbidden);
        Assert.Equal("70000.0000", (await ReportAsync(scoped, $"sales?{range}&branch_id={otherBranch}&metrics=net"))["totals"]!["net"]!.GetValue<string>());
    }

    [Fact]
    public async Task Facts_Always_ReconcileWithTheSalesSource()
    {
        var (till, product, admin, today) = await ScenarioAsync("7000.0000");
        await CashSaleAsync(till, product, 7000m, 2m);
        var voided = await CashSaleAsync(till, product, 7000m, 3m);
        await CashSaleAsync(till, product, 7000m);
        await OkAsync(await TryVoidAsync(admin, voided));
        await ProcessOutboxAsync();

        var report = await ReportAsync(admin, $"sales?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&metrics=total,net,units,sales_count");
        var (total, units, count) = await WithScopeAsync(async sp =>
        {
            var source = sp.GetRequiredService<ISalesFactsSource>();
            var from = DateTimeOffset.UtcNow.AddDays(-2);
            var to = DateTimeOffset.UtcNow.AddDays(2);
            decimal sum = 0m, quantity = 0m;
            var sales = 0;
            await foreach (var sale in source.StreamCompletedAsync(from, to))
            {
                if (sale.VoidedAt is null)
                {
                    sum += sale.Lines.Sum(line => line.Total);
                    quantity += sale.Lines.Sum(line => line.Quantity);
                    sales++;
                }
            }

            return (sum, quantity, sales);
        });

        Assert.Equal(total, Dec4(report["totals"]!["total"]));
        Assert.Equal(21000m, total);
        Assert.Equal(units, decimal.Parse(report["totals"]!["units"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(count, report["totals"]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Rebuild_AfterTheFactsDrift_DetectsAndRepairsThem()
    {
        var (till, product, admin, today) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m);
        var voided = await CashSaleAsync(till, product, 10000m);
        await OkAsync(await TryVoidAsync(admin, voided));
        await ProcessOutboxAsync();

        var clean = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: false));
        await ExecuteSqlAsync("UPDATE reporting.sales_daily_facts SET total = total + 999, net = net + 999");
        await ExecuteSqlAsync("DELETE FROM reporting.payments_void_facts");
        var drifted = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: false));
        var repaired = await WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var result = await sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: true);
            await transaction.CommitAsync();
            return result;
        });
        var again = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: false));

        Assert.Equal(0, clean.Value.Mismatches);
        Assert.Equal(2, clean.Value.SalesChecked);
        Assert.True(drifted.Value.Mismatches >= 2);
        Assert.False(drifted.Value.Repaired);
        Assert.True(repaired.Value.Repaired);
        Assert.Equal(0, again.Value.Mismatches);
        Assert.Equal("10000.0000", (await ReportAsync(admin, $"sales?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&metrics=total"))["totals"]!["total"]!.GetValue<string>());
    }

    [Fact]
    public async Task Consumers_WhenAnEventIsDeliveredAgain_DoNotProjectItTwice()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), DateTimeOffset.UtcNow, 4000m), setup.BranchId);
        await ProcessOutboxAsync();
        await ExecuteSqlAsync("UPDATE platform.outbox SET dispatched_at = NULL, attempts = 0");
        await ProcessOutboxAsync();
        var today = await TodayAsync();

        var report = await ReportAsync(admin, $"sales?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&metrics=net,sales_count");

        Assert.Equal("4000.0000", report["totals"]!["net"]!.GetValue<string>());
        Assert.Equal(1, report["totals"]!["sales_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task EventPayloads_OfASale_CarryMoneyAndQuantitiesAsStrings()
    {
        var (till, product, _, _) = await ScenarioAsync("2500.0000");
        await CashSaleAsync(till, product, 2500m, 2m);

        Assert.Equal("string", await ScalarAsync<string>("SELECT jsonb_typeof(payload->'total') FROM platform.outbox WHERE type = 'sale.completed'"));
        Assert.Equal("5000.0000", await ScalarAsync<string>("SELECT payload->>'total' FROM platform.outbox WHERE type = 'sale.completed'"));
        Assert.Equal("2.000", await ScalarAsync<string>("SELECT payload->'lines'->0->>'quantity' FROM platform.outbox WHERE type = 'sale.completed'"));
        Assert.Equal("5000.0000", await ScalarAsync<string>("SELECT payload->'payments'->0->>'amount' FROM platform.outbox WHERE type = 'sale.completed'"));
        Assert.Equal("string", await ScalarAsync<string>("SELECT jsonb_typeof(payload->'amount') FROM platform.outbox WHERE type = 'payment.captured'"));
        Assert.Equal("COP", await ScalarAsync<string>("SELECT payload->>'currency' FROM platform.outbox WHERE type = 'payment.captured'"));
        Assert.Equal(1, await ScalarAsync<int>("SELECT schema_version FROM platform.outbox WHERE type = 'sale.completed'"));
    }
}
