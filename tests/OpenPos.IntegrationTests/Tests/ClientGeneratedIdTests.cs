// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>D-06: identifiers chosen by the client are UUID v7; anything else is a VALIDATION_FAILED field error on <c>id</c>.</summary>
[Collection(ApiCollection.Name)]
public sealed class ClientGeneratedIdTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private static async Task AssertRejectedAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        var error = body["errors"]!.AsArray().Single(node => node!["field"]!.GetValue<string>() == field)!;
        Assert.Equal("invalid_uuid_v7", error["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task CreateSale_WithAVersion4Id_IsRejectedAndWithAVersion7IdIsAccepted()
    {
        var till = await OpenTillAsync();

        await AssertRejectedAsync(await till.Client.PostAsJsonAsync("/api/v1/sales", new { id = Guid.NewGuid() }, Json), "id");
        var id = Guid.CreateVersion7();
        var created = await till.Client.PostAsJsonAsync("/api/v1/sales", new { id }, Json);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(id, (await ReadAsync(created))["id"]!.GetValue<Guid>());
        Assert.Equal(0, await CountAsync("sales.sales", $"id = '{Guid.Empty}'"));
    }

    [Fact]
    public async Task CompleteSale_WithAVersion4PaymentId_IsRejectedWithTheNestedField()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "1500.0000");
        var sale = await SaleOfAsync(till.Client, product);

        var response = await TryCompleteAsync(till.Client, sale, [new { id = Guid.NewGuid(), method_id = PaymentMethodIds.Cash, amount = "1500.0000" }]);

        await AssertRejectedAsync(response, "payments[0].id");
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task CreateProduct_WithVersion4Ids_IsRejectedForTheProductAndItsVariant()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/products", new { id = Guid.NewGuid(), name = "X", variant = new { id = Guid.NewGuid(), price = "10.0000" } }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var fields = (await ReadAsync(response))["errors"]!.AsArray().Select(node => node!["field"]!.GetValue<string>()).ToList();
        Assert.Contains("id", fields);
        Assert.Contains("variant.id", fields);
        var ok = await admin.PostAsJsonAsync("/api/v1/products", new { id = Guid.CreateVersion7(), name = "Y", variant = new { id = Guid.CreateVersion7(), price = "10.0000" } }, Json);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
    }

    [Fact]
    public async Task CreateCategoryCustomerAndAdjustment_WithVersion4Ids_AreRejected()
    {
        var (admin, branch) = (await CreateAdminClientAsync(), (await CompleteSetupAsync()).BranchId);

        await AssertRejectedAsync(await admin.PostAsJsonAsync("/api/v1/categories", new { id = Guid.NewGuid(), name = "Cat" }, Json), "id");
        await AssertRejectedAsync(await admin.PostAsJsonAsync("/api/v1/customers", new { id = Guid.NewGuid(), type = "PERSON", full_name = "Ana" }, Json), "id");
        await AssertRejectedAsync(
            await admin.PostAsJsonAsync("/api/v1/stock-adjustments", new { id = Guid.NewGuid(), branch_id = branch, reason_code = "CORRECTION", lines = Array.Empty<object>() }, Json),
            "id");
    }

    [Fact]
    public async Task RecordCashMovement_WithAVersion4Id_IsRejected()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var response = await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{IdOf(session)}/movements", new { id = Guid.NewGuid(), type = "OUT", amount = "1000.0000", reason_code = "PETTY_EXPENSE" });

        await AssertRejectedAsync(response, "id");
        Assert.Equal(0, await CountAsync("cash.cash_movements"));
    }
}
