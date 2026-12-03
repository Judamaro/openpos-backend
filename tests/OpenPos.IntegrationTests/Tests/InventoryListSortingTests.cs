// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>F9a: <c>?sort=</c> on the inventory lists (stock, movements, adjustments, alerts, discrepancies) and the uniform <c>invalid_sort</c> / <c>invalid_cursor</c> errors.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryListSortingTests(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    private async Task<List<JsonNode>> AllPagesAsync(HttpClient client, string url, int limit = 2)
    {
        var items = new List<JsonNode>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            var response = await client.GetAsync($"{url}{separator}limit={limit}" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor)));
            Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
            var page = await ReadAsync(response);
            items.AddRange(page["data"]!.AsArray().Select(item => item!));
            cursor = page["next_cursor"]?.GetValue<string>();
            pages++;
        }
        while (cursor is not null);

        Assert.True(pages >= 2, $"{url} fit in a single page");
        return items;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string field, string code)
    {
        var body = await ReadAsync(response);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        Assert.Equal(field, body["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal(code, body["errors"]![0]!["code"]!.GetValue<string>());
    }

    private static async Task AssertListRejectsBadSortAndCursorAsync(HttpClient client, string url, string sortA, string sortB)
    {
        var and = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        await AssertErrorAsync(await client.GetAsync($"{url}{and}sort=bogus"), "sort", "invalid_sort");
        await AssertErrorAsync(await client.GetAsync($"{url}{and}sort={sortA},{sortA}"), "sort", "invalid_sort");
        await AssertErrorAsync(await client.GetAsync($"{url}{and}cursor=garbage"), "cursor", "invalid_cursor");

        var page = await ReadAsync(await client.GetAsync($"{url}{and}sort={sortA}&limit=1"));
        var cursor = Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>());
        await AssertErrorAsync(await client.GetAsync($"{url}{and}sort={sortB}&limit=1&cursor={cursor}"), "cursor", "invalid_cursor");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{url}{and}sort={sortA}&limit=1&cursor={cursor}")).StatusCode);
    }

    private async Task<(HttpClient Admin, Guid BranchId, List<TestVariant> Variants)> StockedAsync(params string[] quantities)
    {
        var (admin, branchId) = await AdminAndBranchAsync();
        var variants = new List<TestVariant>();
        for (var index = 0; index < quantities.Length; index++)
        {
            var variant = await CreateVariantAsync(admin, $"Item {index}");
            await ReceiveAsync(admin, branchId, variant.Id, quantities[index]);
            variants.Add(variant);
        }

        return (admin, branchId, variants);
    }

    [Fact]
    public async Task Stock_SortedByOnHand_PageWithTiesBrokenByVariant()
    {
        var (admin, branchId, variants) = await StockedAsync("5.000", "2.000", "9.000", "2.000", "7.000");

        var ascending = await AllPagesAsync(admin, $"/api/v1/stock?branch_id={branchId}&sort=on_hand");
        var descending = await AllPagesAsync(admin, $"/api/v1/stock?branch_id={branchId}&sort=-on_hand");
        var byDefault = await AllPagesAsync(admin, $"/api/v1/stock?branch_id={branchId}");

        Assert.Equal([2m, 2m, 5m, 7m, 9m], ascending.Select(item => decimal.Parse(item["on_hand"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal([9m, 7m, 5m, 2m, 2m], descending.Select(item => decimal.Parse(item["on_hand"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(variants.Select(variant => variant.Id).Order(), byDefault.Select(item => item["variant_id"]!.GetValue<Guid>()));
        Assert.Equal(5, ascending.Select(item => item["variant_id"]!.GetValue<Guid>()).Distinct().Count());
        Assert.Equal(5, descending.Select(item => item["variant_id"]!.GetValue<Guid>()).Distinct().Count());
    }

    [Fact]
    public async Task Stock_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        var (admin, branchId, _) = await StockedAsync("1.000", "2.000");

        await AssertListRejectsBadSortAndCursorAsync(admin, $"/api/v1/stock?branch_id={branchId}", "on_hand", "-on_hand");
    }

    [Fact]
    public async Task Movements_SortedByCreationTime_PageInEitherDirection()
    {
        var (admin, branchId, variants) = await StockedAsync("1.000");
        foreach (var quantity in new[] { "2.000", "3.000", "4.000", "5.000" })
        {
            await ReceiveAsync(admin, branchId, variants[0].Id, quantity);
        }

        var url = $"/api/v1/stock/{variants[0].Id}/movements?branch_id={branchId}";
        var byDefault = await AllPagesAsync(admin, url);
        var ascending = await AllPagesAsync(admin, url + "&sort=created_at");
        var descending = await AllPagesAsync(admin, url + "&sort=-created_at");

        var balances = ascending.Select(item => decimal.Parse(item["balance_after"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal([1m, 3m, 6m, 10m, 15m], balances);
        Assert.Equal(balances.AsEnumerable().Reverse(), byDefault.Select(item => decimal.Parse(item["balance_after"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(byDefault.Select(item => item["id"]!.GetValue<Guid>()), descending.Select(item => item["id"]!.GetValue<Guid>()));
        await AssertListRejectsBadSortAndCursorAsync(admin, $"/api/v1/stock/{variants[0].Id}/movements?branch_id={branchId}", "created_at", "-created_at");
    }

    [Fact]
    public async Task Adjustments_SortedByNumberAndCreationTime_PageInOrder()
    {
        var (admin, branchId, variants) = await StockedAsync("1.000", "1.000", "1.000", "1.000", "1.000");

        var byDefault = await AllPagesAsync(admin, $"/api/v1/stock-adjustments?branch_id={branchId}");
        var ascending = await AllPagesAsync(admin, $"/api/v1/stock-adjustments?branch_id={branchId}&sort=number");
        var byTime = await AllPagesAsync(admin, $"/api/v1/stock-adjustments?branch_id={branchId}&sort=-created_at");

        var numbers = ascending.Select(item => item["number"]!.GetValue<long>()).ToList();
        Assert.Equal(variants.Count, numbers.Count);
        Assert.Equal(numbers.Order(), numbers);
        Assert.Equal(numbers.AsEnumerable().Reverse(), byDefault.Select(item => item["number"]!.GetValue<long>()));
        Assert.Equal(numbers.AsEnumerable().Reverse(), byTime.Select(item => item["number"]!.GetValue<long>()));
        await AssertListRejectsBadSortAndCursorAsync(admin, $"/api/v1/stock-adjustments?branch_id={branchId}", "number", "-number");
    }

    [Fact]
    public async Task Alerts_AndDiscrepancies_ValidateSortAndCursor()
    {
        var (admin, branchId) = await AdminAndBranchAsync();
        var variantIds = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            var variant = await CreateVariantAsync(admin, $"Low {index}", threshold: "10.000");
            await ReceiveAsync(admin, branchId, variant.Id, "20.000");
            var take = await AdjustAsync(admin, branchId, "DAMAGE", [Line(variant.Id, "-15.000")], note: "broken");
            Assert.True(HttpStatusCode.Created == take.StatusCode, await take.Content.ReadAsStringAsync());
            variantIds.Add(variant.Id);
        }

        foreach (var variantId in variantIds)
        {
            await ExecuteSqlAsync(
                "INSERT INTO inventory.stock_discrepancies (id, branch_id, variant_id, quantity_short, status, created_at, updated_at, version) VALUES (@id, @branch, @variant, 1, 'OPEN', now() + (@offset * interval '1 second'), now(), 1)",
                ("id", Guid.CreateVersion7()),
                ("branch", branchId),
                ("variant", variantId),
                ("offset", variantIds.IndexOf(variantId)));
        }

        var alerts = await AllPagesAsync(admin, $"/api/v1/stock-alerts?branch_id={branchId}&sort=triggered_at");
        var alertsNewest = await AllPagesAsync(admin, $"/api/v1/stock-alerts?branch_id={branchId}");
        var discrepancies = await AllPagesAsync(admin, $"/api/v1/stock-discrepancies?branch_id={branchId}&sort=created_at");
        var discrepanciesNewest = await AllPagesAsync(admin, $"/api/v1/stock-discrepancies?branch_id={branchId}");

        Assert.Equal(3, alerts.Count);
        Assert.Equal(alerts.Select(item => item["id"]!.GetValue<Guid>()).Reverse(), alertsNewest.Select(item => item["id"]!.GetValue<Guid>()));
        Assert.Equal(variantIds, discrepancies.Select(item => item["variant_id"]!.GetValue<Guid>()));
        Assert.Equal(variantIds.AsEnumerable().Reverse(), discrepanciesNewest.Select(item => item["variant_id"]!.GetValue<Guid>()));
        await AssertListRejectsBadSortAndCursorAsync(admin, $"/api/v1/stock-alerts?branch_id={branchId}", "triggered_at", "-triggered_at");
        await AssertListRejectsBadSortAndCursorAsync(admin, $"/api/v1/stock-discrepancies?branch_id={branchId}", "created_at", "-created_at");
    }
}
