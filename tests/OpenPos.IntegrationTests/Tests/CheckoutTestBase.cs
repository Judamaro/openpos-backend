// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the checkout tests (F5b): payments, complete, void, stock and the SQL checks of the sale side.</summary>
public abstract class CheckoutTestBase(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    protected static object CashPayment(string amount, string? tendered = null) =>
        new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Cash, amount, tendered_amount = tendered };

    protected static object CardPayment(string amount, string? reference = "482913") =>
        new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Card, amount, reference };

    protected static object TransferPayment(string amount, string? reference = "TR123456", Guid? proof = null) =>
        new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Transfer, amount, reference, proof_asset_id = proof };

    protected static Task<HttpResponseMessage> TryCompleteAsync(HttpClient client, JsonNode sale, object[] payments, string? idempotencyKey = null, bool print = false, int? version = null, string? note = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/complete")
        {
            Content = JsonContent.Create(new { payments, print, note }, options: Json),
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version ?? VersionOf(sale)}\"");
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    protected async Task<JsonNode> CompleteAsync(HttpClient client, JsonNode sale, params object[] payments) =>
        await OkAsync(await TryCompleteAsync(client, sale, payments));

    protected static Task<HttpResponseMessage> TryVoidAsync(HttpClient client, JsonNode sale, string? reason = "TYPING_ERROR", string? note = null, string? overrideToken = null, string? idempotencyKey = null) =>
        SendAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/void", new { reason_code = reason, note }, overrideToken, idempotencyKey ?? Guid.NewGuid().ToString());

    /// <summary>A sale with one product in the till, ready to complete.</summary>
    protected async Task<JsonNode> SaleOfAsync(HttpClient client, Product product, string quantity = "1") =>
        await AddAsync(client, await NewSaleAsync(client), product, quantity);

    /// <summary>A product that does not track stock (the default product of the catalog does, and would need stock to sell).</summary>
    protected async Task<Product> PlainProductAsync(string name, string price, Guid? taxProfileId = null)
    {
        var admin = await CreateAdminClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name, track_stock = false, tax_profile_id = taxProfileId, variant = new { price, cost = "1000.0000" } }, Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        return new Product(body["variant"]!["id"]!.GetValue<Guid>(), body["variant"]!["sku"]!.GetValue<string>());
    }

    protected async Task<(Product Product, Guid BranchId, HttpClient Admin)> TrackedProductAsync(string name, string price, string stock)
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var product = await NewProductAsync(name, price);
        var response = await admin.PostAsJsonAsync(
            "/api/v1/stock-adjustments",
            new { branch_id = setup.BranchId, reason_code = "CORRECTION", post = true, lines = new[] { new { variant_id = product.VariantId, quantity_delta = stock, unit_cost = "1000.0000" } } },
            Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (product, setup.BranchId, admin);
    }

    protected Task<decimal> StockAsync(Guid branchId, Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce((SELECT on_hand FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v), 0)", ("b", branchId), ("v", variantId));

    protected async Task<string> ProblemCodeAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.True(status == response.StatusCode, await response.Content.ReadAsStringAsync());
        return (await ReadAsync(response))["code"]!.GetValue<string>();
    }

    protected Task<long> CountAsync(string table, string where = "true") => ScalarAsync<long>($"SELECT count(*) FROM {table} WHERE {where}");

    protected static decimal Num(JsonNode? node) => node!.GetValue<decimal>();
}
