// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the inventory tests: variants, adjustments and direct SQL checks of the ledger. Everything else goes through the real API.</summary>
public abstract class InventoryTestBase(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    protected sealed record TestVariant(Guid Id, string Sku);

    protected async Task<(HttpClient Admin, Guid BranchId)> AdminAndBranchAsync()
    {
        var setup = await CompleteSetupAsync();
        return (await CreateAdminClientAsync(), setup.BranchId);
    }

    protected async Task<TestVariant> CreateVariantAsync(
        HttpClient admin,
        string name,
        string? sku = null,
        bool trackStock = true,
        bool allowNegative = false,
        string? threshold = null,
        string cost = "1000.0000",
        string price = "3500.0000")
    {
        var product = await CreatedAsync(admin, "/api/v1/products", new
        {
            name,
            track_stock = trackStock,
            allow_negative_stock = allowNegative,
            variant = new { sku, price, cost, low_stock_threshold = threshold },
        });
        return new TestVariant(product["variant"]!["id"]!.GetValue<Guid>(), product["variant"]!["sku"]!.GetValue<string>());
    }

    protected static object Line(Guid variantId, string delta, string? unitCost = null) => new { variant_id = variantId, quantity_delta = delta, unit_cost = unitCost };

    protected static Task<HttpResponseMessage> AdjustAsync(HttpClient client, Guid branchId, string? reason, IEnumerable<object> lines, bool post = true, string? note = null, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/stock-adjustments")
        {
            Content = JsonContent.Create(new { branch_id = branchId, reason_code = reason, note, post, lines }),
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request);
    }

    /// <summary>Puts stock in through a posted CORRECTION adjustment (an entry with a cost).</summary>
    protected async Task ReceiveAsync(HttpClient client, Guid branchId, Guid variantId, string quantity, string? unitCost = "1000.0000")
    {
        var response = await AdjustAsync(client, branchId, "CORRECTION", [Line(variantId, quantity, unitCost)]);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Initial stock through the CSV import (the INITIAL movement).</summary>
    protected async Task<HttpResponseMessage> ImportInitialStockAsync(HttpClient client, Guid branchId, string csv, string? idempotencyKey = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "stock.csv" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/imports/initial-stock?branch_id={branchId}") { Content = form };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await client.SendAsync(request);
    }

    protected Task<decimal> OnHandAsync(Guid branchId, Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce((SELECT on_hand FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v), 0)", ("b", branchId), ("v", variantId));

    protected Task<decimal> AvgCostAsync(Guid branchId, Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce((SELECT avg_cost FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v), 0)", ("b", branchId), ("v", variantId));

    protected Task<long> MovementCountAsync(Guid variantId, string? type = null) =>
        ScalarAsync<long>("SELECT count(*) FROM inventory.stock_movements WHERE variant_id = @v AND (@t::text IS NULL OR type = @t)", ("v", variantId), ("t", type));

    protected Task<decimal> MovementSumAsync(Guid branchId, Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce(sum(quantity), 0) FROM inventory.stock_movements WHERE branch_id = @b AND variant_id = @v", ("b", branchId), ("v", variantId));

    protected Task<long> OutboxCountAsync(string type) => ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = @t", ("t", type));

    protected Task<long> ActiveAlertCountAsync(Guid variantId) =>
        ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts WHERE variant_id = @v AND status = 'ACTIVE'", ("v", variantId));

    /// <summary>Calls the sale contract like Sales will: in a scope of its own, with whatever transaction the call opens.</summary>
    protected Task<T> WithLedgerAsync<T>(Func<IInventoryLedger, Task<T>> action) => WithScopeAsync(sp => action(sp.GetRequiredService<IInventoryLedger>()));

    protected async Task<OpenPos.SharedKernel.Results.Result<IReadOnlyList<SaleStockLine>>> SellAsync(Guid branchId, Guid saleId, bool offline, params (Guid VariantId, decimal Quantity)[] lines)
    {
        var result = await WithLedgerAsync(ledger => ledger.RecordSaleAsync(new SaleStockRequest(branchId, saleId, offline, [.. lines.Select(line => new SaleStockLineRequest(line.VariantId, line.Quantity))])));
        return result.IsSuccess ? OpenPos.SharedKernel.Results.Result<IReadOnlyList<SaleStockLine>>.Success(result.Value.Lines) : result.Error;
    }

    protected static async Task<(string Code, JsonNode Body)> ProblemAsync(HttpResponseMessage response)
    {
        var body = await ReadAsync(response);
        return (body["code"]!.GetValue<string>(), body);
    }

    protected Task<int> DispatchOutboxAsync() => WithScopeAsync(sp => sp.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync());

    protected Task<bool> TransactionIsOpenAsync() => WithScopeAsync(sp => Task.FromResult(sp.GetRequiredService<IUnitOfWork>().IsActive));
}
