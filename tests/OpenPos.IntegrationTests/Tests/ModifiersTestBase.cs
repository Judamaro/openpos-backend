// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the modifier tests: groups, options and assignments through the public API.</summary>
public abstract class ModifiersTestBase(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    protected static object Option(string name, string priceDelta, Guid? consumes = null, string? quantity = null) =>
        new { name, price_delta = priceDelta, consumes_variant_id = consumes, consumes_quantity = consumes is null ? null : quantity ?? "1.000" };

    protected static object GroupBody(string name, int min, int max, params object[] options) => new { name, min_select = min, max_select = max, options };

    protected async Task<JsonNode> CreateGroupAsync(HttpClient admin, string name, int min, int max, params object[] options) =>
        await CreatedAsync(admin, "/api/v1/modifier-groups", GroupBody(name, min, max, options));

    /// <summary>Assigns the groups sending the current <c>ETag</c> of the product as <c>If-Match</c>.</summary>
    protected async Task<HttpResponseMessage> AssignAsync(HttpClient admin, JsonNode product, params JsonNode[] groups) =>
        await AssignAtAsync(admin, product, await CurrentETagAsync(admin, product), groups);

    protected Task<HttpResponseMessage> AssignAtAsync(HttpClient admin, JsonNode product, string? version, params JsonNode[] groups) =>
        PutAsync(admin, $"/api/v1/products/{IdOf(product)}/modifier-groups", new { group_ids = groups.Select(IdOf).ToArray() }, version);

    protected async Task<string> CurrentETagAsync(HttpClient admin, JsonNode product) => ETagOf(await admin.GetAsync($"/api/v1/products/{IdOf(product)}"));

    protected static Guid VariantOf(JsonNode product) => product["variant"]!["id"]!.GetValue<Guid>();

    protected static Guid OptionId(JsonNode group, string name) => group["options"]!.AsArray().Single(node => node!["name"]!.GetValue<string>() == name)!["id"]!.GetValue<Guid>();

    /// <summary>Puts <paramref name="stock"/> units of a tracked product in the branch at the given unit cost.</summary>
    protected async Task AddStockAsync(HttpClient admin, Guid branchId, Guid variantId, string stock, string cost = "1000.0000")
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/stock-adjustments",
            new { branch_id = branchId, reason_code = "CORRECTION", post = true, lines = new[] { new { variant_id = variantId, quantity_delta = stock, unit_cost = cost } } },
            Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>The scenario of the spec: a hamburger (no stock tracking) with the group Extras (0..3) whose "Extra queso" adds 2000 and consumes 1 "Queso tajado".</summary>
    protected sealed record Burger(Till Till, HttpClient Admin, JsonNode Product, JsonNode Cheese, JsonNode Extras, Guid ExtraCheese, Guid NoOnion, Guid Bacon);

    protected async Task<Burger> BurgerScenarioAsync(string cheeseStock = "10", string burgerPrice = "18000.0000", bool noDiscount = false)
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var cheese = await CreateProductAsync(admin, "Queso tajado", "500.0000", sku: "QUE-0001", cost: "1000.0000");
        await AddStockAsync(admin, till.BranchId, VariantOf(cheese), cheeseStock);
        var extras = await CreateGroupAsync(
            admin,
            "Extras",
            0,
            3,
            Option("Extra queso", "2000.0000", VariantOf(cheese), "1.000"),
            Option("Sin cebolla", "0.0000"),
            Option("Tocineta", "3000.0000"));
        var burger = await CreatedAsync(
            admin,
            "/api/v1/products",
            new { name = "Hamburguesa", track_stock = false, no_discount = noDiscount, variant = new { sku = "HAM-0001", price = burgerPrice, cost = "1000.0000" } });
        Assert.Equal(HttpStatusCode.OK, (await AssignAsync(admin, burger, extras)).StatusCode);
        return new Burger(till, admin, burger, cheese, extras, OptionId(extras, "Extra queso"), OptionId(extras, "Sin cebolla"), OptionId(extras, "Tocineta"));
    }

    protected Task<HttpResponseMessage> AddWithModifiersAsync(HttpClient client, JsonNode sale, Guid variantId, string quantity, params Guid[] modifiers) =>
        TryAddLineAsync(client, sale, new { variant_id = variantId, quantity, modifiers });

    protected async Task<JsonNode> SaleWithModifiersAsync(Burger scenario, string quantity, params Guid[] modifiers)
    {
        var sale = await NewSaleAsync(scenario.Till.Client);
        return await OkAsync(await AddWithModifiersAsync(scenario.Till.Client, sale, VariantOf(scenario.Product), quantity, modifiers));
    }
}
