// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>F9a: <c>?sort=</c> on the paginated lists of the catalog, sales, identity and platform modules, and the uniform <c>invalid_sort</c> / <c>invalid_cursor</c> errors.</summary>
[Collection(ApiCollection.Name)]
public sealed class ListSortingTests(OpenPosFixture fixture) : PlatformTestBase(fixture)
{
    /// <summary>Follows <c>next_cursor</c> until the last page and returns the items of every page (at least two pages are expected).</summary>
    private async Task<List<JsonNode>> AllPagesAsync(HttpClient client, string url, int limit = 2)
    {
        var items = new List<JsonNode>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            var page = await OkAsync(await GetAsync(client, $"{url}{separator}limit={limit}" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor))));
            items.AddRange(page["data"]!.AsArray().Select(item => item!));
            cursor = page["next_cursor"]?.GetValue<string>();
            pages++;
        }
        while (cursor is not null);

        Assert.True(pages >= 2, $"{url} fit in a single page");
        return items;
    }

    private async Task<List<string>> ScalarListAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private async Task AssertSortFailuresAsync(HttpClient client, string url)
    {
        var unknown = await GetAsync(client, $"{url}?sort=bogus");
        var duplicate = await GetAsync(client, $"{url}?sort=-created_at,created_at");
        var tooMany = await GetAsync(client, $"{url}?sort=a,b,c");
        var garbage = await GetAsync(client, $"{url}?cursor=garbage");

        foreach (var (response, field, code) in new[] { (unknown, "sort", "invalid_sort"), (duplicate, "sort", "invalid_sort"), (tooMany, "sort", "invalid_sort"), (garbage, "cursor", "invalid_cursor") })
        {
            var body = await ReadAsync(response);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
            Assert.Equal(field, body["errors"]![0]!["field"]!.GetValue<string>());
            Assert.Equal(code, body["errors"]![0]!["code"]!.GetValue<string>());
        }

        Assert.Contains("Allowed sort fields", (await ReadAsync(unknown))["detail"]!.GetValue<string>());
    }

    private async Task AssertCursorOfAnotherSortIsRejectedAsync(HttpClient client, string url, string sortA, string sortB)
    {
        var page = await OkAsync(await GetAsync(client, $"{url}?sort={sortA}&limit=1"));
        var cursor = Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>());

        var response = await GetAsync(client, $"{url}?sort={sortB}&limit=1&cursor={cursor}");
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("cursor", body["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal("invalid_cursor", body["errors"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, $"{url}?sort={sortA}&limit=1&cursor={cursor}")).StatusCode);
    }

    // ----- catalog ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Products_SortedByNameAscendingAndDescending_PageWithoutGapsOrDuplicates()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        foreach (var name in new[] { "Cherry", "apple", "Date", "banana", "Elder" })
        {
            await CreateProductAsync(admin, name);
        }

        var ascending = await AllPagesAsync(admin, "/api/v1/products?sort=name");
        var descending = await AllPagesAsync(admin, "/api/v1/products?sort=-name");
        var byDefault = await AllPagesAsync(admin, "/api/v1/products");

        string[] expected = ["apple", "banana", "Cherry", "Date", "Elder"];
        Assert.Equal(expected, ascending.Select(item => item["name"]!.GetValue<string>()));
        Assert.Equal(expected.Reverse(), descending.Select(item => item["name"]!.GetValue<string>()));
        Assert.Equal(expected, byDefault.Select(item => item["name"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Products_SortedByTwoKeysWithMixedDirections_PageInOrder()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        foreach (var (name, price) in new[] { ("Delta", "200.0000"), ("Alpha", "100.0000"), ("Charlie", "200.0000"), ("Bravo", "300.0000"), ("Echo", "300.0000"), ("Foxtrot", "100.0000") })
        {
            await CreateProductAsync(admin, name, price);
        }

        var items = await AllPagesAsync(admin, "/api/v1/products?sort=-price,name", limit: 3);

        Assert.Equal(["Bravo", "Echo", "Charlie", "Delta", "Alpha", "Foxtrot"], items.Select(item => item["name"]!.GetValue<string>()));
        Assert.Equal(6, items.Select(item => item["id"]!.GetValue<Guid>()).Distinct().Count());
    }

    [Fact]
    public async Task Products_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Apple");
        await CreateProductAsync(admin, "Banana");

        await AssertSortFailuresAsync(admin, "/api/v1/products");
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, "/api/v1/products", "name", "-name");
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, "/api/v1/products", "name", "sku");
    }

    // ----- sales ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sales_SortedByTotal_PageWithTiesBrokenById()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "1000.0000");
        foreach (var quantity in new[] { 1m, 3m, 2m, 3m, 1m })
        {
            await CashSaleAsync(till, product, 1000m, quantity);
        }

        var ascending = await AllPagesAsync(till.Client, "/api/v1/sales?sort=total");
        var descending = await AllPagesAsync(till.Client, "/api/v1/sales?sort=-total");
        var byTicket = await AllPagesAsync(till.Client, "/api/v1/sales?sort=ticket_number");
        var byDefault = await AllPagesAsync(till.Client, "/api/v1/sales");

        Assert.Equal(["1000.0000", "1000.0000", "2000.0000", "3000.0000", "3000.0000"], ascending.Select(item => item["total"]!.GetValue<string>()));
        Assert.Equal(["3000.0000", "3000.0000", "2000.0000", "1000.0000", "1000.0000"], descending.Select(item => item["total"]!.GetValue<string>()));
        Assert.Equal(["A-00000001", "A-00000002", "A-00000003", "A-00000004", "A-00000005"], byTicket.Select(item => item["ticket_number"]!.GetValue<string>()));
        Assert.Equal(["A-00000005", "A-00000004", "A-00000003", "A-00000002", "A-00000001"], byDefault.Select(item => item["ticket_number"]!.GetValue<string>()));
        Assert.Equal(5, ascending.Select(item => item["id"]!.GetValue<Guid>()).Distinct().Count());
        Assert.Equal(5, descending.Select(item => item["id"]!.GetValue<Guid>()).Distinct().Count());

        // The tie-breaker follows the direction of the last key, so the ids of equal totals come out in the order the database sorts them.
        Assert.Equal(await ScalarListAsync("SELECT id::text FROM sales.sales ORDER BY total, id"), ascending.Select(item => item["id"]!.GetValue<Guid>().ToString()));
        Assert.Equal(await ScalarListAsync("SELECT id::text FROM sales.sales ORDER BY total DESC, id DESC"), descending.Select(item => item["id"]!.GetValue<Guid>().ToString()));
    }

    [Fact]
    public async Task Sales_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "1000.0000");
        await CashSaleAsync(till, product, 1000m);
        await CashSaleAsync(till, product, 1000m, 2m);

        await AssertSortFailuresAsync(till.Client, "/api/v1/sales");
        await AssertCursorOfAnotherSortIsRejectedAsync(till.Client, "/api/v1/sales", "-total", "total");
    }

    [Fact]
    public async Task CustomerSales_SortedByTotal_PageAndRejectABadSortOrCursor()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "1000.0000");
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var customerId = customer["id"]!.GetValue<Guid>();
        foreach (var quantity in new[] { 2m, 1m, 3m })
        {
            await CashSaleAsync(till, product, 1000m, quantity, customerId);
        }

        var descending = await AllPagesAsync(admin, $"/api/v1/customers/{customerId}/sales?sort=-total");
        var byDefault = await AllPagesAsync(admin, $"/api/v1/customers/{customerId}/sales");

        Assert.Equal(["3000.0000", "2000.0000", "1000.0000"], descending.Select(item => item["total"]!.GetValue<string>()));
        Assert.Equal(["3000.0000", "1000.0000", "2000.0000"], byDefault.Select(item => item["total"]!.GetValue<string>()));
        Assert.Equal("invalid_sort", (await ReadAsync(await GetAsync(admin, $"/api/v1/customers/{customerId}/sales?sort=bogus")))["errors"]![0]!["code"]!.GetValue<string>());
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, $"/api/v1/customers/{customerId}/sales", "-total", "total");
    }

    // ----- identity ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Users_SortedByUsernameAndCreationTime_PageInOrder()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        foreach (var username in new[] { "carlos", "ana", "dario", "bea" })
        {
            await CreateUserAsync("cajero", username);
        }

        var everyone = await ScalarListAsync("SELECT username FROM identity.users ORDER BY username COLLATE \"C\"");
        var ascending = await AllPagesAsync(admin, "/api/v1/users?sort=username");
        var descending = await AllPagesAsync(admin, "/api/v1/users?sort=-username");
        var byDefault = await AllPagesAsync(admin, "/api/v1/users");
        var newest = await AllPagesAsync(admin, "/api/v1/users?sort=-created_at");

        Assert.Equal(everyone, ascending.Select(item => item["username"]!.GetValue<string>()));
        Assert.Equal(everyone.AsEnumerable().Reverse(), descending.Select(item => item["username"]!.GetValue<string>()));
        Assert.Equal(everyone, byDefault.Select(item => item["username"]!.GetValue<string>()));
        Assert.Equal(["bea", "dario", "ana", "carlos"], newest.Take(4).Select(item => item["username"]!.GetValue<string>()));
        Assert.Equal(everyone.Count, newest.Select(item => item["id"]!.GetValue<Guid>()).Distinct().Count());
    }

    [Fact]
    public async Task Users_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await CreateUserAsync("cajero", "ana");

        await AssertSortFailuresAsync(admin, "/api/v1/users");
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, "/api/v1/users", "username", "full_name");
    }

    // ----- platform ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Audit_SortedBySequenceAndCreationTime_PageInOrder()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await TakeBackupAsync(admin);
        await TakeBackupAsync(admin);

        var sequences = await ScalarListAsync("SELECT seq::text FROM platform.audit_log ORDER BY seq");
        var expected = sequences.Select(long.Parse).ToList();
        var byDefault = await AllPagesAsync(admin, "/api/v1/audit");
        var ascending = await AllPagesAsync(admin, "/api/v1/audit?sort=seq");
        var descending = await AllPagesAsync(admin, "/api/v1/audit?sort=-seq");
        var byTime = await AllPagesAsync(admin, "/api/v1/audit?sort=created_at");

        Assert.Equal(expected.AsEnumerable().Reverse(), byDefault.Select(item => item["seq"]!.GetValue<long>()));
        Assert.Equal(expected, ascending.Select(item => item["seq"]!.GetValue<long>()));
        Assert.Equal(expected.AsEnumerable().Reverse(), descending.Select(item => item["seq"]!.GetValue<long>()));
        Assert.Equal(expected.Count, byTime.Select(item => item["seq"]!.GetValue<long>()).Distinct().Count());
        Assert.Equal(byTime.Select(item => item["created_at"]!.GetValue<DateTime>()).Order(), byTime.Select(item => item["created_at"]!.GetValue<DateTime>()));
    }

    [Fact]
    public async Task Audit_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        await AssertSortFailuresAsync(admin, "/api/v1/audit");
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, "/api/v1/audit", "seq", "-seq");
        Assert.Equal("invalid_sort", (await ReadAsync(await GetAsync(admin, "/api/v1/audit?sort=action")))["errors"]![0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Backups_SortedByStartTime_PageInEitherDirection()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var ids = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            ids.Add((await TakeBackupAsync(admin))["id"]!.GetValue<Guid>());
        }

        var byDefault = await AllPagesAsync(admin, "/api/v1/backups");
        var ascending = await AllPagesAsync(admin, "/api/v1/backups?sort=started_at");
        var descending = await AllPagesAsync(admin, "/api/v1/backups?sort=-started_at");

        Assert.Equal(ids.AsEnumerable().Reverse(), byDefault.Select(item => item["id"]!.GetValue<Guid>()));
        Assert.Equal(ids, ascending.Select(item => item["id"]!.GetValue<Guid>()));
        Assert.Equal(ids.AsEnumerable().Reverse(), descending.Select(item => item["id"]!.GetValue<Guid>()));
        await AssertCursorOfAnotherSortIsRejectedAsync(admin, "/api/v1/backups", "started_at", "-started_at");
    }

    [Fact]
    public async Task Backups_WithAnInvalidSortOrCursor_FailWithTheUniformCodes()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var unknown = await ReadAsync(await GetAsync(admin, "/api/v1/backups?sort=size_bytes"));
        var garbage = await ReadAsync(await GetAsync(admin, "/api/v1/backups?cursor=garbage"));

        Assert.Equal("invalid_sort", unknown["errors"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("invalid_cursor", garbage["errors"]![0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task OpenApi_DocumentsTheSortParameterWithItsAllowedFields()
    {
        var document = await OkAsync(await GetAsync(Client, "/api/v1/openapi.json"));

        var parameters = document["paths"]!["/api/v1/products"]!["get"]!["parameters"]!.AsArray();
        var sort = parameters.Single(parameter => parameter!["name"]!.GetValue<string>() == "sort")!;

        Assert.Contains("name, sku, price, created_at, updated_at", sort["description"]!.GetValue<string>());
        Assert.Contains("Default: name", sort["description"]!.GetValue<string>());
    }
}
