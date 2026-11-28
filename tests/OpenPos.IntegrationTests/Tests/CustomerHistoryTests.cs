// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-02: purchase history and stats of a customer (consumers of sale.completed / sale.voided, Sales contract, permissions).</summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerHistoryTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private async Task<(Till Till, Product Product, HttpClient Admin, Guid CustomerId)> ScenarioAsync(string price = "10000.0000")
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", price);
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        return (till, product, admin, customer["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Stats_AfterVoidingOneOfThreePurchases_ExcludeTheVoidedOne()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        var first = await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await ProcessOutboxAsync();
        var before = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));
        await OkAsync(await TryVoidAsync(admin, first));
        await ProcessOutboxAsync();

        var after = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));

        Assert.Equal(3, before["purchases_count"]!.GetValue<int>());
        Assert.Equal("30000.0000", before["total_spent"]!.GetValue<string>());
        Assert.Equal(2, after["purchases_count"]!.GetValue<int>());
        Assert.Equal("20000.0000", after["total_spent"]!.GetValue<string>());
        Assert.Equal("10000.0000", after["avg_ticket"]!.GetValue<string>());
        Assert.NotNull(after["last_purchase_at"]);
        Assert.Equal("COP", after["currency"]!.GetValue<string>());
        Assert.Equal(product.VariantId, after["top_products"]![0]!["variant_id"]!.GetValue<Guid>());
        Assert.Equal("2.000", after["top_products"]![0]!["units"]!.GetValue<string>());
    }

    [Fact]
    public async Task Stats_KeepTheFiveMostBoughtProducts()
    {
        var (till, _, admin, customerId) = await ScenarioAsync();
        var products = new List<Product>();
        for (var index = 1; index <= 6; index++)
        {
            products.Add(await PlainProductAsync($"Producto {index}", "1000.0000"));
        }

        for (var index = 0; index < 6; index++)
        {
            await CashSaleAsync(till, products[index], 1000m, quantity: index + 1, customerId: customerId);
        }

        await ProcessOutboxAsync();

        var stats = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));

        var top = stats["top_products"]!.AsArray();
        Assert.Equal(5, top.Count);
        Assert.Equal(products[5].VariantId, top[0]!["variant_id"]!.GetValue<Guid>());
        Assert.Equal("6.000", top[0]!["units"]!.GetValue<string>());
        Assert.DoesNotContain(top, item => item!["variant_id"]!.GetValue<Guid>() == products[0].VariantId);
    }

    [Fact]
    public async Task Stats_ForConsumidorFinalAndNewCustomers_AreNeverRecordedOrEmpty()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m);
        await ProcessOutboxAsync();

        var empty = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));
        var unknown = await GetAsync(admin, $"/api/v1/customers/{Guid.NewGuid()}/stats");

        Assert.Equal(0, await CountAsync("customers.customer_stats"));
        Assert.Equal(0, empty["purchases_count"]!.GetValue<int>());
        Assert.Equal("0.0000", empty["total_spent"]!.GetValue<string>());
        Assert.Empty(empty["top_products"]!.AsArray());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Stats_WhenTheEventsAreDeliveredTwice_AreCountedOnce()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await ProcessOutboxAsync();
        await ExecuteSqlAsync("UPDATE platform.outbox SET dispatched_at = NULL, attempts = 0");
        await ProcessOutboxAsync();

        var stats = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));

        Assert.Equal(1, stats["purchases_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Stats_LastPurchase_MovesBackWhenTheLatestPurchaseIsVoided()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m, customerId: customerId);
        var latest = await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await ProcessOutboxAsync();
        var firstAt = await ScalarAsync<DateTime>("SELECT min(completed_at) FROM sales.sales WHERE status = 'COMPLETED'");
        await OkAsync(await TryVoidAsync(admin, latest));
        await ProcessOutboxAsync();

        var stats = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));

        Assert.Equal(firstAt.Ticks / 10, stats["last_purchase_at"]!.GetValue<DateTime>().ToUniversalTime().Ticks / 10);
    }

    [Fact]
    public async Task History_ListsCompletedAndVoidedSalesNewestFirstWithKeysetPagination()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        var sales = new List<JsonNode>();
        for (var index = 0; index < 5; index++)
        {
            sales.Add(await CashSaleAsync(till, product, 10000m, customerId: customerId));
        }

        await OkAsync(await TryVoidAsync(admin, sales[3]));
        await CashSaleAsync(till, product, 10000m);

        var first = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?limit=2"));
        var second = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?limit=2&cursor={Uri.EscapeDataString(first["next_cursor"]!.GetValue<string>())}"));
        var third = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?limit=2&cursor={Uri.EscapeDataString(second["next_cursor"]!.GetValue<string>())}"));

        var ids = first["data"]!.AsArray().Concat(second["data"]!.AsArray()).Concat(third["data"]!.AsArray()).Select(item => item!["sale_id"]!.GetValue<Guid>()).ToList();
        Assert.Equal(sales.Select(IdOf).Reverse(), ids);
        Assert.Null(third["next_cursor"]);
        Assert.Equal("COMPLETED", first["data"]![0]!["status"]!.GetValue<string>());
        Assert.False(first["data"]![0]!["voided"]!.GetValue<bool>());
        Assert.Equal("10000.0000", first["data"]![0]!["total"]!.GetValue<string>());
        Assert.Equal(sales[4]["ticket_number"]!.GetValue<string>(), first["data"]![0]!["ticket_number"]!.GetValue<string>());
        Assert.Equal("VOIDED", first["data"]![1]!["status"]!.GetValue<string>());
        Assert.True(first["data"]![1]!["voided"]!.GetValue<bool>());
    }

    [Fact]
    public async Task History_FiltersByDateAndRejectsBadInput()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m, customerId: customerId);

        var future = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?from={DateTime.UtcNow.AddDays(1):yyyy-MM-ddTHH:mm:ssZ}"));
        var past = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-ddTHH:mm:ssZ}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-ddTHH:mm:ssZ}"));

        Assert.Empty(future["data"]!.AsArray());
        Assert.Single(past["data"]!.AsArray());
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?cursor=garbage")));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/customers/{Guid.NewGuid()}/sales")).StatusCode);
    }

    [Fact]
    public async Task History_LinesNeedTheHistoryPermission()
    {
        var (till, product, _, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m, customerId: customerId);
        var summary = CreateAuthenticatedClient("customers.read");
        var detailed = CreateAuthenticatedClient("customers.read", "customers.history.read");
        var nothing = CreateAuthenticatedClient("pos.catalog.read");

        var short1 = await OkAsync(await GetAsync(summary, $"/api/v1/customers/{customerId}/sales"));
        var full = await OkAsync(await GetAsync(detailed, $"/api/v1/customers/{customerId}/sales"));

        Assert.Equal("10000.0000", short1["data"]![0]!["total"]!.GetValue<string>());
        Assert.NotNull(short1["data"]![0]!["ticket_number"]);
        Assert.NotNull(short1["data"]![0]!["completed_at"]);
        Assert.Null(short1["data"]![0]!["lines"]);
        Assert.Equal(product.VariantId, full["data"]![0]!["lines"]![0]!["variant_id"]!.GetValue<Guid>());
        Assert.Equal("1.000", full["data"]![0]!["lines"]![0]!["quantity"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(nothing, $"/api/v1/customers/{customerId}/sales")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(nothing, $"/api/v1/customers/{customerId}/stats")).StatusCode);
    }

    [Fact]
    public async Task Verification_RecomputesTheStatsFromSalesAndRepairsTheDrift()
    {
        var (till, product, admin, customerId) = await ScenarioAsync();
        await CashSaleAsync(till, product, 10000m, 2m, customerId);
        var voided = await CashSaleAsync(till, product, 10000m, customerId: customerId);
        await OkAsync(await TryVoidAsync(admin, voided));
        await ProcessOutboxAsync();

        var clean = await WithScopeAsync(sp => sp.GetRequiredService<CustomerStatsVerifier>().VerifyAsync(repair: false));
        await ExecuteSqlAsync("UPDATE customers.customer_stats SET purchases_count = 9, total_spent = 99999");
        await ExecuteSqlAsync("UPDATE customers.customer_product_stats SET units = 50");
        var drifted = await WithScopeAsync(sp => sp.GetRequiredService<CustomerStatsVerifier>().VerifyAsync(repair: false));
        var repaired = await WithScopeAsync(sp => sp.GetRequiredService<CustomerStatsVerifier>().VerifyAsync(repair: true));
        var again = await WithScopeAsync(sp => sp.GetRequiredService<CustomerStatsVerifier>().VerifyAsync(repair: false));

        Assert.Equal(0, clean.Drifted);
        Assert.Equal(1, drifted.Drifted);
        Assert.False(drifted.Repaired);
        Assert.True(repaired.Repaired);
        Assert.Equal(0, again.Drifted);
        var stats = await OkAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/stats"));
        Assert.Equal(1, stats["purchases_count"]!.GetValue<int>());
        Assert.Equal("20000.0000", stats["total_spent"]!.GetValue<string>());
        Assert.Equal("2.000", stats["top_products"]![0]!["units"]!.GetValue<string>());
    }
}
