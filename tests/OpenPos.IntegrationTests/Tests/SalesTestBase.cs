// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the sales tests: a till (user on a paired terminal with an open cash session) and calls with the sale version.</summary>
public abstract class SalesTestBase(OpenPosFixture fixture) : CashTestBase(fixture)
{
    protected sealed record Till(HttpClient Client, TestUser User, Guid TerminalId, Guid BranchId, Guid RegisterId, Guid SessionId);

    protected sealed record Product(Guid VariantId, string Sku);

    /// <summary>A user with the role on a newly paired terminal, signed in by PIN, with the cash session of the register open.</summary>
    protected async Task<Till> OpenTillAsync(string role = "cajero")
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (terminalId, deviceToken) = await PairTerminalAsync(admin, setup.RegisterId);
        var user = await CreateUserAsync(role);

        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await ReadAsync(login))["access_token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var session = await OpenAsync(client, setup.RegisterId);
        return new Till(client, user, terminalId, setup.BranchId, setup.RegisterId, IdOf(session));
    }

    protected async Task<Product> NewProductAsync(string name, string price = "3500.0000", Guid? categoryId = null, bool noDiscount = false, bool allowZeroPrice = false, string sellBy = "UNIT", string[]? barcodes = null, Guid? taxProfileId = null)
    {
        var admin = await CreateAdminClientAsync();
        var response = await admin.PostAsJsonAsync(
            "/api/v1/products",
            new
            {
                name,
                category_id = categoryId,
                tax_profile_id = taxProfileId,
                no_discount = noDiscount,
                allow_zero_price = allowZeroPrice,
                sell_by = sellBy,
                variant = new { price, cost = "1000.0000", barcodes = barcodes?.Select(code => new { code }).ToArray() },
            },
            Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        return new Product(body["variant"]!["id"]!.GetValue<Guid>(), body["variant"]!["sku"]!.GetValue<string>());
    }

    protected async Task SetBusinessAsync(object patch)
    {
        var admin = await CreateAdminClientAsync();
        var current = await admin.GetAsync("/api/v1/settings/business");
        var version = ETagOf(current);
        var response = await PatchAsync(admin, "/api/v1/settings/business", patch, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ----- calls --------------------------------------------------------------------------------------------------------------

    protected static int VersionOf(JsonNode sale) => sale["version"]!.GetValue<int>();

    protected static Task<HttpResponseMessage> SendVersionedAsync(HttpClient client, HttpMethod method, string url, int version, object? body = null, string? overrideToken = null, string? ifMatch = null, bool withIfMatch = true)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (withIfMatch)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch ?? $"\"{version}\"");
        }

        if (overrideToken is not null)
        {
            request.Headers.Add("X-Override-Token", overrideToken);
        }

        return client.SendAsync(request);
    }

    protected async Task<JsonNode> NewSaleAsync(HttpClient client, Guid? id = null, object? extra = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/sales", extra ?? new { id }, Json);
        return await OkAsync(response, HttpStatusCode.Created);
    }

    protected Task<HttpResponseMessage> TryAddLineAsync(HttpClient client, JsonNode sale, object body, string? overrideToken = null) =>
        SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/lines", VersionOf(sale), body, overrideToken);

    protected async Task<JsonNode> AddAsync(HttpClient client, JsonNode sale, Product product, string quantity = "1") =>
        await OkAsync(await TryAddLineAsync(client, sale, new { variant_id = product.VariantId, quantity }));

    protected Task<HttpResponseMessage> TryPatchLineAsync(HttpClient client, JsonNode sale, Guid lineId, object body, string? overrideToken = null) =>
        SendVersionedAsync(client, HttpMethod.Patch, $"/api/v1/sales/{IdOf(sale)}/lines/{lineId}", VersionOf(sale), body, overrideToken);

    protected Task<HttpResponseMessage> TryLineDiscountAsync(HttpClient client, JsonNode sale, Guid lineId, string type, string value, string? reason = "PROMOTION", string? overrideToken = null) =>
        SendVersionedAsync(client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/lines/{lineId}/discount", VersionOf(sale), new { type, value, reason_code = reason }, overrideToken);

    protected Task<HttpResponseMessage> TryDocumentDiscountAsync(HttpClient client, JsonNode sale, string type, string value, string? reason = "PROMOTION", string? overrideToken = null) =>
        SendVersionedAsync(client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/discount", VersionOf(sale), new { type, value, reason_code = reason }, overrideToken);

    protected static Guid LineId(JsonNode sale, int index) => sale["lines"]![index]!["id"]!.GetValue<Guid>();

    protected static decimal Total(JsonNode node, string field = "total") => Dec(node[field]);

    protected async Task<JsonNode> GetSaleAsync(HttpClient client, JsonNode sale) => await GetOkAsync(client, $"/api/v1/sales/{IdOf(sale)}");

    protected Task<string> SaleStatusAsync(JsonNode sale) => ScalarAsync<string>("SELECT status FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))!;

    /// <summary>EAN-13 of a 12-digit prefix (scale labels are printed with their check digit).</summary>
    protected static string WithCheckDigit(string twelveDigits)
    {
        var sum = twelveDigits.Select((digit, index) => (digit - '0') * (index % 2 == 0 ? 1 : 3)).Sum();
        return twelveDigits + ((10 - (sum % 10)) % 10);
    }
}
