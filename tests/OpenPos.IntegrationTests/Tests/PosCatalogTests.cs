// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Text.Json.Nodes;
using System.Net.Http.Json;
using OpenPos.IntegrationTests.Infrastructure;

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

    private static IEnumerable<string> Names(JsonNode response) => response["data"]!.AsArray().Select(p => p!["display_name"]!.GetValue<string>());

    [Fact]
    public async Task A_barcode_resolves_to_its_variant()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Gaseosa 400 ml", sku: "BEB-0042", barcodes: [Gaseosa]);
        var cashier = await CashierAsync();

        var response = await cashier.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["matched_by"]!.GetValue<string>().ShouldBe("BARCODE");
        body["variant"]!["id"]!.GetValue<Guid>().ShouldBe(product["variant"]!["id"]!.GetValue<Guid>());
        body["variant"]!["sku"]!.GetValue<string>().ShouldBe("BEB-0042");
        body["variant"]!["price"]!.GetValue<string>().ShouldBe("3500.0000");
        body["embedded_quantity"].ShouldBeNull();
    }

    [Fact]
    public async Task A_sku_resolves_ignoring_case_when_no_barcode_matches()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Gaseosa", sku: "BEB-0042");
        var cashier = await CashierAsync();

        var body = await ReadAsync(await cashier.GetAsync("/api/v1/pos/lookup?code=beb-0042"));

        body["matched_by"]!.GetValue<string>().ShouldBe("SKU");
    }

    [Fact]
    public async Task Scale_barcodes_carry_the_weight_or_the_price()
    {
        var admin = await CreateAdminClientAsync();
        var queso = await CreateCreatedWithInternalCodeAsync(admin, "Queso", "2512345", "WEIGHT");
        await CreateCreatedWithInternalCodeAsync(admin, "Pan por peso", "2012345".Replace("2012345", "2054321"), "UNIT");
        var cashier = await CashierAsync();

        var weight = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/lookup?code={WithCheckDigit("251234501250")}"));
        weight["matched_by"]!.GetValue<string>().ShouldBe("SCALE");
        weight["embedded_quantity"]!.GetValue<string>().ShouldBe("1.250");
        weight["embedded_price"].ShouldBeNull();
        weight["variant"]!["id"]!.GetValue<Guid>().ShouldBe(queso["variant"]!["id"]!.GetValue<Guid>());

        var price = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/lookup?code={WithCheckDigit("205432100850")}"));
        price["matched_by"]!.GetValue<string>().ShouldBe("SCALE");
        price["embedded_price"]!.GetValue<string>().ShouldBe("850.0000");
        price["embedded_quantity"].ShouldBeNull();
    }

    private async Task<JsonNode> CreateCreatedWithInternalCodeAsync(HttpClient admin, string name, string code, string sellBy)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/products",
            new { name, sell_by = sellBy, variant = new { price = "30000", barcodes = new[] { new { code, symbology = "INTERNAL" } } } },
            Json);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    [Fact]
    public async Task An_unknown_code_is_not_found_and_an_empty_code_is_invalid()
    {
        await CreateAdminClientAsync();
        var cashier = await CashierAsync();

        var missing = await cashier.GetAsync("/api/v1/pos/lookup?code=000");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOf(missing)).ShouldBe("CODE_NOT_FOUND");
        (await cashier.GetAsync("/api/v1/pos/lookup?code=")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_code_that_is_one_items_barcode_and_anothers_sku_is_ambiguous()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Con código", sku: "A-1", barcodes: [Gaseosa]);
        await CreateProductAsync(admin, "Con sku", sku: Gaseosa);
        var cashier = await CashierAsync();

        var response = await cashier.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("CODE_AMBIGUOUS");
    }

    [Fact]
    public async Task The_search_ignores_accents_and_case()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Café molido 500 g");
        await CreateProductAsync(admin, "Té verde");
        var cashier = await CashierAsync();

        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=cafe"))).Pipe(Names).ShouldBe(["Café molido 500 g"]);
        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=CAFÉ"))).Pipe(Names).ShouldBe(["Café molido 500 g"]);
        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=te"))).Pipe(Names).ShouldBe(["Té verde"]);
    }

    [Fact]
    public async Task The_search_matches_word_prefixes_brand_sku_and_substrings()
    {
        var admin = await CreateAdminClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Café molido 500 g", brand = "Juan Valdez", variant = new { sku = "CAF-0007", price = "9000" } }, Json);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        await CreateProductAsync(admin, "Azúcar blanca");
        var cashier = await CashierAsync();

        foreach (var query in new[] { "mol caf", "valdez", "juan", "caf-00", "molid", "olido", "500 g" })
        {
            (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/search?q={Uri.EscapeDataString(query)}"))).Pipe(Names).ShouldBe(["Café molido 500 g"], $"query '{query}'");
        }

        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=zzz"))).Pipe(Names).ShouldBeEmpty();
        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=%25_%27"))).Pipe(Names).ShouldBeEmpty(); // LIKE wildcards and quotes are plain text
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

        names.ShouldBe(["Leche", "Leche deslactosada", "Leche entera"]);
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

        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=queso"))).Pipe(Names).ShouldBe(["Queso costeño", "Queso de juguete"]);
        (await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=queso&limit=1")))["data"]!.AsArray().Count.ShouldBe(1);
        (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/search?q=queso&category_id={lacteos["id"]!.GetValue<Guid>()}"))).Pipe(Names).ShouldBe(["Queso costeño"]);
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

        item["sku"]!.GetValue<string>().ShouldBe("BEB-1");
        item["price"]!.GetValue<string>().ShouldBe("3500.0000");
        item["tax_profile_id"]!.GetValue<Guid>().ShouldBe(profile["id"]!.GetValue<Guid>()); // effective: inherited from the category
        item["stock_available"].ShouldBeNull(); // no stock row yet: nothing is known about this variant
        item.AsObject().ContainsKey("image_url").ShouldBeTrue();
    }

    [Fact]
    public async Task The_catalog_endpoints_need_the_pos_permission()
    {
        var anonymous = NewClient();
        await CompleteSetupAsync();
        (await anonymous.GetAsync("/api/v1/pos/search?q=a")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var noPermission = CreateAuthenticatedClient("catalog.read");
        (await noPermission.GetAsync("/api/v1/pos/search?q=a")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await noPermission.GetAsync("/api/v1/pos/lookup?code=a")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await noPermission.GetAsync("/api/v1/pos/catalog-snapshot")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CreateAuthenticatedClient("pos.catalog.read").GetAsync("/api/v1/pos/search?q=a")).StatusCode.ShouldBe(HttpStatusCode.OK);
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
        first["changed"]!.AsArray().Count.ShouldBe(3);
        first["deleted"]!.AsArray().ShouldBeEmpty();
        first["has_more"]!.GetValue<bool>().ShouldBeFalse();
        var cursor = first["next_cursor"]!.GetValue<string>();

        (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}")))["changed"]!.AsArray().ShouldBeEmpty();

        // Alfa changes price, Beta is deleted, Gamma is archived (the POS must drop both).
        await PutAsync(admin, $"/api/v1/variants/{a["variant"]!["id"]!.GetValue<Guid>()}/price", new { price = "4000.0000" }, "\"1\"");
        await admin.DeleteAsync($"/api/v1/products/{b["id"]!.GetValue<Guid>()}");
        await admin.PostAsync($"/api/v1/products/{c["id"]!.GetValue<Guid>()}/archive", null);

        var second = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}"));
        var changed = second["changed"]!.AsArray();
        changed.Count.ShouldBe(1);
        changed[0]!["display_name"]!.GetValue<string>().ShouldBe("Alfa");
        changed[0]!["price"]!.GetValue<string>().ShouldBe("4000.0000");
        second["deleted"]!.AsArray().Select(id => id!.GetValue<Guid>()).Order().ShouldBe(new[] { b["variant"]!["id"]!.GetValue<Guid>(), c["variant"]!["id"]!.GetValue<Guid>() }.Order());

        // Product-level edits also move the cursor.
        var cursor2 = second["next_cursor"]!.GetValue<string>();
        await PatchAsync(admin, $"/api/v1/products/{a["id"]!.GetValue<Guid>()}", new { name = "Alfa 2" }, "\"1\"");
        (await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor2}")))["changed"]![0]!["display_name"]!.GetValue<string>().ShouldBe("Alfa 2");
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
            seen.AddRange(page["changed"]!.AsArray().Select(p => p!["display_name"]!.GetValue<string>()));
            cursor = page["next_cursor"]!.GetValue<string>();
            more = page["has_more"]!.GetValue<bool>();
        }
        while (more && ++guard < 5);

        seen.Order().ShouldBe(["P1", "P2", "P3"]);
    }
}

internal static class FunctionalExtensions
{
    public static TResult Pipe<T, TResult>(this T value, Func<T, TResult> function) => function(value);
}
