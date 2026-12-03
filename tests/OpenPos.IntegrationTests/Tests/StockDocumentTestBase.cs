// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers shared by the physical count and transfer tests: JSON requests with optional headers, a second branch and ledger invariants.</summary>
public abstract class StockDocumentTestBase(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    protected static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body = null,
        string? ifMatch = null,
        string? idempotencyKey = null,
        string? overrideToken = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (overrideToken is not null)
        {
            request.Headers.Add("X-Override-Token", overrideToken);
        }

        return client.SendAsync(request);
    }

    protected static async Task<JsonNode> OkBodyAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, text);
        return JsonNode.Parse(text)!;
    }

    protected static string Quoted(JsonNode node) => $"\"{node["version"]!.GetValue<int>()}\"";

    protected async Task<Guid> CreateBranchAsync(HttpClient admin, string code, string name = "Sucursal Norte")
    {
        var body = await OkBodyAsync(await SendAsync(admin, HttpMethod.Post, "/api/v1/branches", new { code, name, timezone = "America/Bogota" }), HttpStatusCode.Created);
        return body["id"]!.GetValue<Guid>();
    }

    protected async Task DeactivateBranchAsync(HttpClient admin, Guid branchId)
    {
        var branch = await OkBodyAsync(await admin.GetAsync($"/api/v1/branches/{branchId}"));
        await OkBodyAsync(await SendAsync(admin, HttpMethod.Post, $"/api/v1/branches/{branchId}/deactivate", null, Quoted(branch)));
    }

    /// <summary>on_hand must equal the sum of the movements of the variant in the branch (INV-01 invariant).</summary>
    protected async Task AssertLedgerBalancedAsync(Guid branchId, params Guid[] variantIds)
    {
        foreach (var variantId in variantIds)
        {
            Assert.Equal(await MovementSumAsync(branchId, variantId), await OnHandAsync(branchId, variantId));
        }
    }

    protected Task<string?> LastEventPayloadAsync(string type) =>
        ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = @t ORDER BY occurred_at DESC, id DESC LIMIT 1", ("t", type));
}
