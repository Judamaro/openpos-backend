// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the purchasing tests: suppliers, orders and receipts through the real API.</summary>
public abstract class PurchasingTestBase(OpenPosFixture fixture) : StockDocumentTestBase(fixture)
{
    protected async Task<JsonNode> CreateSupplierAsync(HttpClient admin, string name = "Proveedor Uno", string? taxId = null, string? code = null) =>
        await OkBodyAsync(await SendAsync(admin, HttpMethod.Post, "/api/v1/suppliers", new { name, tax_id = taxId, code }), HttpStatusCode.Created);

    protected static object PLine(Guid variantId, string quantity, string? unitCost = null) => new { variant_id = variantId, quantity_ordered = quantity, unit_cost = unitCost };

    protected async Task<JsonNode> CreateOrderAsync(HttpClient client, Guid supplierId, Guid branchId, params object[] lines) =>
        await OkBodyAsync(await SendAsync(client, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = supplierId, branch_id = branchId, lines }), HttpStatusCode.Created);

    protected static Task<HttpResponseMessage> OrderActionAsync(HttpClient client, Guid id, string action, string? ifMatch = null) =>
        SendAsync(client, HttpMethod.Post, $"/api/v1/purchase-orders/{id}/{action}", null, ifMatch);

    protected async Task<JsonNode> ApprovedOrderAsync(HttpClient client, Guid supplierId, Guid branchId, params object[] lines)
    {
        var order = await CreateOrderAsync(client, supplierId, branchId, lines);
        return await OkBodyAsync(await OrderActionAsync(client, order["id"]!.GetValue<Guid>(), "approve"));
    }

    protected static Task<HttpResponseMessage> CreateReceiptAsync(HttpClient client, object body) =>
        SendAsync(client, HttpMethod.Post, "/api/v1/goods-receipts", body);

    protected static Task<HttpResponseMessage> PostReceiptAsync(HttpClient client, Guid id, string? key = null, string? overrideToken = null) =>
        SendAsync(client, HttpMethod.Post, $"/api/v1/goods-receipts/{id}/post", null, null, key, overrideToken);

    protected static Guid Id(JsonNode node) => node["id"]!.GetValue<Guid>();

    protected static Guid LineOf(JsonNode order, int index = 0) => order["lines"]![index]!["id"]!.GetValue<Guid>();

    protected async Task<JsonNode> GetOrderAsync(HttpClient client, Guid id) => await OkBodyAsync(await client.GetAsync($"/api/v1/purchase-orders/{id}"));

    protected async Task<string> OverrideTokenAsync(HttpClient client, TestUser supervisor, string permission)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission }, Json);
        return (await OkBodyAsync(response))["override_token"]!.GetValue<string>();
    }
}
