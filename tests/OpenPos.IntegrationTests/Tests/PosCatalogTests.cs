// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-04: code lookup, text search and the offline catalog snapshot.</summary>
public sealed class PosCatalogTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private const string Gaseosa = "7702004003508";

    private static string WithCheckDigit(string twelve)
    {
        var sum = 0;
        var weight = 3;
        for (var i = twelve.Length - 1; i >= 0; i--)
        {
            sum += (twelve[i] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }

        return twelve + ((10 - (sum % 10)) % 10);
    }

    private async Task<HttpClient> CashierAsync() => (await CreateCashierClientAsync()).Client;

    private static IEnumerable<string> Names(JsonNode response) => response["data"]!.AsArray().Select(node => node!["display_name"]!.GetValue<string>());

    [Fact]
    public async Task A_barcode_resolves_to_its_variant()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Gaseosa 400 ml", sku: "BEB-0042", barcodes: [Gaseosa]);
        var cashier = await CashierAsync();

        var response = await cashier.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}");

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal("BARCODE", body["matched_by"]!.GetValue<string>());
        Assert.Equal(product["variant"]!["id"]!.GetValue<Guid>(), body["variant"]!["id"]!.GetValue<Guid>());
        Assert.Equal("BEB-0042", body["variant"]!["sku"]!.GetValue<string>());
        Assert.Equal("3500.0000", body["variant"]!["price"]!.GetValue<string>());
        Assert.Null(body["embedded_quantity"]);
    }

    [Fact]
    public async Task A_sku_resolves_ignoring_case_when_no_barcode_matches()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Gaseosa", sku: "BEB-0042");
        var cashier = await CashierAsync();

        var body = await ReadAsync(await cashier.GetAsync("/api/v1/pos/lookup?code=beb-0042"));

        Assert.Equal("SKU", body["matched_by"]!.GetValue<string>());
    }

    [Fact]
    public async Task Scale_barcodes_carry_the_weight_or_the_price()
    {
        var admin = await CreateAdminClientAsync();
        var queso = await CreateCreatedWithInternalCodeAsync(admin, "Queso", "2512345", "WEIGHT");
        await CreateCreatedWithInternalCodeAsync(admin, "Pan por peso", "2012345".Replace("2012345", "2054321"), "UNIT");
        var cashier = await CashierAsync();

        var weight = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/lookup?code={WithCheckDigit("251234501250")}"));
        Assert.Equal("SCALE", weight["matched_by"]!.GetValue<string>());
        Assert.Equal("1.250", weight["embedded_quantity"]!.GetValue<string>());
        Assert.Null(weight["embedded_price"]);
        Assert.Equal(queso["variant"]!["id"]!.GetValue<Guid>(), weight["variant"]!["id"]!.GetValue<Guid>());

        var price = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/lookup?code={WithCheckDigit("205432100850")}"));
        Assert.Equal("SCALE", price["matched_by"]!.GetValue<string>());
        Assert.Equal("850.0000", price["embedded_price"]!.GetValue<string>());
        Assert.Null(price["embedded_quantity"]);
    }

    private async Task<JsonNode> CreateCreatedWithInternalCodeAsync(HttpClient admin, string name, string code, string sellBy)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/products",
            new { name, sell_by = sellBy, variant = new { price = "30000", barcodes = new[] { new { code, symbology = "INTERNAL" } } } },
            Json);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    [Fact]
    public async Task An_unknown_code_is_not_found_and_an_empty_code_is_invalid()
    {
        await CreateAdminClientAsync();
        var cashier = await CashierAsync();

        var missing = await cashier.GetAsync("/api/v1/pos/lookup?code=000");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("CODE_NOT_FOUND", (await CodeOf(missing)));
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.GetAsync("/api/v1/pos/lookup?code=")).StatusCode);
    }

    [Fact]
    public async Task A_code_that_is_one_items_barcode_and_anothers_sku_is_ambiguous()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Con código", sku: "A-1", barcodes: [Gaseosa]);
        await CreateProductAsync(admin, "Con sku", sku: Gaseosa);
        var cashier = await CashierAsync();

        var response = await cashier.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("CODE_AMBIGUOUS", (await CodeOf(response)));
    }

    [Fact]
    public async Task The_search_ignores_accents_and_case()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Café molido 500 g");
        await CreateProductAsync(admin, "Té verde");
        var cashier = await CashierAsync();

        Assert.Equal(new[] { "Café molido 500 g" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=cafe"))).Pipe(Names));
        Assert.Equal(new[] { "Café molido 500 g" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=CAFÉ"))).Pipe(Names));
        Assert.Equal(new[] { "Té verde" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=te"))).Pipe(Names));
    }

    [Fact]
    public async Task The_search_matches_word_prefixes_brand_sku_and_substrings()
    {
        var admin = await CreateAdminClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Café molido 500 g", brand = "Juan Valdez", variant = new { sku = "CAF-0007", price = "9000" } }, Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await CreateProductAsync(admin, "Azúcar blanca");
        var cashier = await CashierAsync();

        foreach (var query in new[] { "mol caf", "valdez", "juan", "caf-00", "molid", "olido", "500 g" })
        {
            Assert.Equal(new[] { "Café molido 500 g" }, (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/search?q={Uri.EscapeDataString(query)}"))).Pipe(Names));
        }

        Assert.Empty((await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=zzz"))).Pipe(Names));
        Assert.Empty((await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=%25_%27"))).Pipe(Names)); // LIKE wildcards and quotes are plain text
    }

    [Fact]
    public async Task Queries_with_like_wildcards_match_them_literally()
    {
        var admin = await CreateAdminClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Gaseosa 50% extra", variant = new { sku = "PROMO_01", price = "3000" } }, Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Gaseosa 500 ml", variant = new { sku = "PROMOX01", price = "2500" } }, Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var cashier = await CashierAsync();

        // "_" in the SKU prefix and the name substring is a literal underscore, not a one-character wildcard (PROMOX01 must not match).
        Assert.Equal(new[] { "Gaseosa 50% extra" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=promo_"))).Pipe(Names));
    }

    [Fact]
    public async Task Exact_matches_come_first_then_the_thirty_day_sales_frequency()
    {
        var admin = await CreateAdminClientAsync();
        var rare = await CreateProductAsync(admin, "Leche entera");
        var popular = await CreateProductAsync(admin, "Leche deslactosada");
        var exact = await CreateProductAsync(admin, "Leche");
        await ExecuteSqlAsync("INSERT INTO catalog.variant_sales_stats (variant_id, units_30d, updated_at) VALUES (@v, 500, now())", ("v", popular["variant"]!["id"]!.GetValue<Guid>()));
        await ExecuteSqlAsync("INSERT INTO catalog.variant_sales_stats (variant_id, units_30d, updated_at) VALUES (@v, 2, now())", ("v", rare["variant"]!["id"]!.GetValue<Guid>()));
        _ = exact;
        var cashier = await CashierAsync();

        var names = Names(await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=leche"))).ToList();

        Assert.Equal(new[] { "Leche", "Leche deslactosada", "Leche entera" }, names);
    }

    [Fact]
    public async Task The_search_returns_only_active_products_and_honours_limit_and_category()
    {
        var admin = await CreateAdminClientAsync();
        var lacteos = await CreateCategoryAsync(admin, "Lácteos");
        var sub = await CreateCategoryAsync(admin, "Quesos", lacteos["id"]!.GetValue<Guid>());
        var queso1 = await CreateProductAsync(admin, "Queso campesino", categoryId: sub["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Queso costeño", categoryId: sub["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Queso de juguete");
        await admin.PostAsync($"/api/v1/products/{queso1["id"]!.GetValue<Guid>()}/archive", null);
        var cashier = await CashierAsync();

        Assert.Equal(new[] { "Queso costeño", "Queso de juguete" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=queso"))).Pipe(Names));
        Assert.Single((await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=queso&limit=1")))["data"]!.AsArray());
        Assert.Equal(new[] { "Queso costeño" }, (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/search?q=queso&category_id={lacteos["id"]!.GetValue<Guid>()}"))).Pipe(Names));
    }

    [Fact]
    public async Task A_query_shorter_than_three_characters_matches_word_prefixes_only()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Té verde");
        await CreateProductAsync(admin, "Leche entera"); // "te" only inside a word: a substring match, not a word prefix
        await CreateProductAsync(admin, "Aceite", sku: "ACE-1");
        var cashier = await CashierAsync();

        Assert.Equal(new[] { "Té verde" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=te"))).Pipe(Names));
        Assert.Equal(new[] { "Té verde" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=" + Uri.EscapeDataString("té")))).Pipe(Names));
        Assert.Equal(new[] { "Aceite" }, (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=ac"))).Pipe(Names));
        Assert.Contains("Leche entera", (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=che"))).Pipe(Names)); // three characters: substring still works
    }

    [Fact]
    public async Task Search_results_carry_the_fields_the_pos_needs()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        var profile = await CreateTaxProfileAsync(admin, "IVA 19%", [rate["id"]!.GetValue<Guid>()]);
        var category = await CreateCategoryAsync(admin, "Bebidas", taxProfileId: profile["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Gaseosa", sku: "BEB-1", categoryId: category["id"]!.GetValue<Guid>(), price: "3500.0000");
        var cashier = await CashierAsync();

        var item = (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=gaseosa")))["data"]![0]!;

        Assert.Equal("BEB-1", item["sku"]!.GetValue<string>());
        Assert.Equal("3500.0000", item["price"]!.GetValue<string>());
        Assert.Equal(profile["id"]!.GetValue<Guid>(), item["tax_profile_id"]!.GetValue<Guid>()); // effective: inherited from the category
        Assert.Null(item["stock_available"]); // no stock row yet: nothing is known about this variant
        Assert.True(item.AsObject().ContainsKey("image_url"));
    }

    [Fact]
    public async Task The_catalog_endpoints_need_the_pos_permission()
    {
        var anonymous = NewClient();
        await CompleteSetupAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/pos/search?q=a")).StatusCode);

        var noPermission = CreateAuthenticatedClient("catalog.read");
        Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.GetAsync("/api/v1/pos/search?q=a")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.GetAsync("/api/v1/pos/lookup?code=a")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.GetAsync("/api/v1/pos/catalog-snapshot")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CreateAuthenticatedClient("pos.catalog.read").GetAsync("/api/v1/pos/search?q=a")).StatusCode);
    }

    [Fact]
    public async Task The_snapshot_returns_changed_and_removed_variants_since_a_cursor()
    {
        var admin = await CreateAdminClientAsync();
        var a = await CreateProductAsync(admin, "Alfa");
        var b = await CreateProductAsync(admin, "Beta");
        var c = await CreateProductAsync(admin, "Gamma");
        var cashier = await CashierAsync();

        var first = await ReadAsync(await cashier.GetAsync("/api/v1/pos/catalog-snapshot"));
        Assert.Equal(3, first["changed"]!.AsArray().Count);
        Assert.Empty(first["deleted"]!.AsArray());
        Assert.False(first["has_more"]!.GetValue<bool>());
        var cursor = first["next_cursor"]!.GetValue<string>();

        Assert.Empty((await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}")))["changed"]!.AsArray());

        // Alfa changes price, Beta is deleted, Gamma is archived (the POS must drop both).
        await PutAsync(admin, $"/api/v1/variants/{a["variant"]!["id"]!.GetValue<Guid>()}/price", new { price = "4000.0000" }, "\"1\"");
        await admin.DeleteAsync($"/api/v1/products/{b["id"]!.GetValue<Guid>()}");
        await admin.PostAsync($"/api/v1/products/{c["id"]!.GetValue<Guid>()}/archive", null);

        var second = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}"));
        var changed = second["changed"]!.AsArray();
        Assert.Single(changed);
        Assert.Equal("Alfa", changed[0]!["display_name"]!.GetValue<string>());
        Assert.Equal("4000.0000", changed[0]!["price"]!.GetValue<string>());
        Assert.Equal(new[] { b["variant"]!["id"]!.GetValue<Guid>(), c["variant"]!["id"]!.GetValue<Guid>() }.Order(), second["deleted"]!.AsArray().Select(id => id!.GetValue<Guid>()).Order());

        // Product-level edits also move the cursor.
        var cursor2 = second["next_cursor"]!.GetValue<string>();
        await PatchAsync(admin, $"/api/v1/products/{a["id"]!.GetValue<Guid>()}", new { name = "Alfa 2" }, "\"1\"");
        Assert.Equal("Alfa 2", (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor2}")))["changed"]![0]!["display_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_snapshot_pages_with_has_more()
    {
        var admin = await CreateAdminClientAsync();
        foreach (var name in new[] { "P1", "P2", "P3" })
        {
            await CreateProductAsync(admin, name);
        }

        var cashier = await CashierAsync();
        var seen = new List<string>();
        string? cursor = null;
        var guard = 0;
        bool more;
        do
        {
            var page = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?limit=2{(cursor is null ? string.Empty : "&since=" + cursor)}"));
            seen.AddRange(page["changed"]!.AsArray().Select(node => node!["display_name"]!.GetValue<string>()));
            cursor = page["next_cursor"]!.GetValue<string>();
            more = page["has_more"]!.GetValue<bool>();
        }
        while (more && ++guard < 5);

        Assert.Equal(new[] { "P1", "P2", "P3" }, seen.Order());
    }
}

internal static class FunctionalExtensions
{
    public static TResult Pipe<T, TResult>(this T value, Func<T, TResult> function) => function(value);
}
