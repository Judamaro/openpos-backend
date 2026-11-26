// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Catalog.Contracts;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-01: categories, products with their default variant, SKUs, barcodes, prices and price history.</summary>
public sealed class CatalogTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private const string Gaseosa = "7702004003508"; // valid EAN-13
    private const string OtherEan = "4006381333931"; // valid EAN-13

    [Fact]
    public async Task Creating_a_product_returns_the_documented_shape()
    {
        var admin = await CreateAdminClientAsync();
        var category = await CreateCategoryAsync(admin, "Bebidas");

        var response = await admin.PostAsJsonAsync("/api/v1/products", new
        {
            category_id = category["id"]!.GetValue<Guid>(),
            name = "Gaseosa 400 ml",
            track_stock = true,
            sell_by = "UNIT",
            variant = new { sku = "BEB-0042", price = "3500.0000", cost = "2100.0000", low_stock_threshold = "12", barcodes = new[] { new { code = Gaseosa, symbology = "EAN13" } } },
        }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        response.Headers.ETag!.Tag.ShouldBe("\"1\"");
        var product = await ReadAsync(response);
        product["sell_by"]!.GetValue<string>().ShouldBe("UNIT");
        product["status"]!.GetValue<string>().ShouldBe("ACTIVE");
        product["tax_profile_id"].ShouldBeNull();
        var variant = product["variant"]!;
        variant["sku"]!.GetValue<string>().ShouldBe("BEB-0042");
        variant["price"]!.GetValue<string>().ShouldBe("3500.0000");
        variant["cost"]!.GetValue<string>().ShouldBe("2100.0000");
        variant["low_stock_threshold"]!.GetValue<string>().ShouldBe("12.000");
        variant["barcodes"]![0]!["code"]!.GetValue<string>().ShouldBe(Gaseosa);
        variant["barcodes"]![0]!["symbology"]!.GetValue<string>().ShouldBe("EAN13");

        var read = await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}"));
        read["name"]!.GetValue<string>().ShouldBe("Gaseosa 400 ml");
        (await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE is_default")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.created'")).ShouldBe(1);
    }

    [Fact]
    public async Task The_client_may_supply_the_ids()
    {
        var admin = await CreateAdminClientAsync();
        var productId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();

        var response = await admin.PostAsJsonAsync("/api/v1/products", new { id = productId, name = "Offline", variant = new { id = variantId, price = "10" } }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["id"]!.GetValue<Guid>().ShouldBe(productId);
        body["variant"]!["id"]!.GetValue<Guid>().ShouldBe(variantId);
    }

    [Fact]
    public async Task Skus_are_generated_from_the_category_prefix_with_a_per_prefix_sequence()
    {
        var admin = await CreateAdminClientAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        var aseo = await CreateCategoryAsync(admin, "Aseo");
        bebidas["code_prefix"]!.GetValue<string>().ShouldBe("BEB");

        (await CreateProductAsync(admin, "Agua", categoryId: bebidas["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>().ShouldBe("BEB-0001");
        (await CreateProductAsync(admin, "Jugo", categoryId: bebidas["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>().ShouldBe("BEB-0002");
        (await CreateProductAsync(admin, "Jabón", categoryId: aseo["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>().ShouldBe("ASE-0001");
        (await CreateProductAsync(admin, "Sin categoría"))["variant"]!["sku"]!.GetValue<string>().ShouldBe("GEN-0001");
    }

    [Fact]
    public async Task A_generated_sku_skips_numbers_taken_by_hand()
    {
        var admin = await CreateAdminClientAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        await CreateProductAsync(admin, "Manual", sku: "BEB-0001", categoryId: bebidas["id"]!.GetValue<Guid>());

        var next = await CreateProductAsync(admin, "Auto", categoryId: bebidas["id"]!.GetValue<Guid>());

        next["variant"]!["sku"]!.GetValue<string>().ShouldBe("BEB-0002");
    }

    [Fact]
    public async Task Skus_are_unique_ignoring_case()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Uno", sku: "ABC-1");

        var duplicate = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Dos", variant = new { sku = "abc-1", price = "5" } }, Json);

        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(duplicate)).ShouldBe("SKU_TAKEN");
    }

    [Fact]
    public async Task Two_simultaneous_creations_with_the_same_sku_produce_one_winner()
    {
        var admin = await CreateAdminClientAsync();
        var gate = new TaskCompletionSource();

        async Task<HttpStatusCode> Post(string name)
        {
            await gate.Task;
            var response = await admin.PostAsJsonAsync("/api/v1/products", new { name, variant = new { sku = "RACE-1", price = "5" } }, Json);
            return response.StatusCode;
        }

        var tasks = new[] { Post("A"), Post("B") }.Select(t => Task.Run(() => t)).ToArray();
        gate.SetResult();
        var codes = await Task.WhenAll(tasks);

        codes.Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        (await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE lower(sku) = 'race-1'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_duplicate_barcode_is_rejected_with_the_sku_that_owns_it()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Gaseosa", sku: "BEB-0042", barcodes: [Gaseosa]);

        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Otra", variant = new { price = "5", barcodes = new[] { new { code = Gaseosa } } } }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await ReadAsync(response);
        problem["code"]!.GetValue<string>().ShouldBe("BARCODE_TAKEN");
        problem["detail"]!.GetValue<string>().ShouldContain("BEB-0042");
        problem["sku"]!.GetValue<string>().ShouldBe("BEB-0042");
    }

    [Fact]
    public async Task Barcode_checksums_are_validated_and_scale_codes_are_stored_as_internal()
    {
        var admin = await CreateAdminClientAsync();

        var bad = await admin.PostAsJsonAsync("/api/v1/products", new { name = "X", variant = new { price = "5", barcodes = new[] { new { code = "7702004003509" } } } }, Json);
        bad.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(bad)).ShouldBe("BARCODE_CHECKSUM_INVALID");

        var ok = await admin.PostAsJsonAsync(
            "/api/v1/products",
            new { name = "Queso", sell_by = "WEIGHT", variant = new { price = "30000", barcodes = new object[] { new { code = "96385074" }, new { code = "2012345", symbology = "INTERNAL" } } } },
            Json);
        ok.StatusCode.ShouldBe(HttpStatusCode.Created, await ok.Content.ReadAsStringAsync());
        (await ReadAsync(ok))["variant"]!["barcodes"]!.AsArray().Select(b => b!["symbology"]!.GetValue<string>()).Order().ShouldBe(["EAN8", "INTERNAL"]);
    }

    [Fact]
    public async Task Zero_prices_need_allow_zero_price_and_negative_prices_are_rejected()
    {
        var admin = await CreateAdminClientAsync();

        var zero = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Gratis", variant = new { price = "0" } }, Json);
        zero.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(zero)).ShouldBe("ZERO_PRICE_NOT_ALLOWED");

        (await admin.PostAsJsonAsync("/api/v1/products", new { name = "Promo", allow_zero_price = true, variant = new { price = "0" } }, Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await admin.PostAsJsonAsync("/api/v1/products", new { name = "Neg", variant = new { price = "-1" } }, Json)).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Weight_products_accept_only_weight_units()
    {
        var admin = await CreateAdminClientAsync();

        var bad = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Queso", sell_by = "WEIGHT", uom = "unit", variant = new { price = "5" } }, Json);
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var ok = await CreateProductAsync(admin, "Queso", sellBy: "WEIGHT", uom: "lb");
        ok["uom"]!.GetValue<string>().ShouldBe("lb");
        (await CreateProductAsync(admin, "Leche", sellBy: "WEIGHT"))["uom"]!.GetValue<string>().ShouldBe("kg");
    }

    // ----- categories ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Categories_have_at_most_four_levels()
    {
        var admin = await CreateAdminClientAsync();
        var parent = (Guid?)null;
        for (var level = 1; level <= 4; level++)
        {
            var created = await CreateCategoryAsync(admin, $"Nivel {level}", parent);
            created["depth"]!.GetValue<int>().ShouldBe(level);
            parent = created["id"]!.GetValue<Guid>();
        }

        var fifth = await admin.PostAsJsonAsync("/api/v1/categories", new { name = "Nivel 5", parent_id = parent }, Json);
        fifth.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(fifth)).ShouldBe("CATEGORY_DEPTH_EXCEEDED");
    }

    [Fact]
    public async Task Moving_a_category_respects_depth_and_cycles()
    {
        var admin = await CreateAdminClientAsync();
        var a = await CreateCategoryAsync(admin, "A");
        var b = await CreateCategoryAsync(admin, "B", a["id"]!.GetValue<Guid>());
        var c = await CreateCategoryAsync(admin, "C", b["id"]!.GetValue<Guid>());
        var x = await CreateCategoryAsync(admin, "X");
        var y = await CreateCategoryAsync(admin, "Y", x["id"]!.GetValue<Guid>());
        var z = await CreateCategoryAsync(admin, "Z", y["id"]!.GetValue<Guid>());

        var cycle = await PatchAsync(admin, $"/api/v1/categories/{a["id"]!.GetValue<Guid>()}", new { parent_id = c["id"]!.GetValue<Guid>() }, "\"1\"");
        cycle.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // A has height 3; under Z (level 3) it would reach level 6.
        var deep = await PatchAsync(admin, $"/api/v1/categories/{a["id"]!.GetValue<Guid>()}", new { parent_id = z["id"]!.GetValue<Guid>() }, "\"1\"");
        (await CodeOf(deep)).ShouldBe("CATEGORY_DEPTH_EXCEEDED");

        var ok = await PatchAsync(admin, $"/api/v1/categories/{c["id"]!.GetValue<Guid>()}", new { parent_id = (Guid?)null }, "\"1\"");
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await ReadAsync(ok))["depth"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task A_category_with_products_or_subcategories_cannot_be_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var parent = await CreateCategoryAsync(admin, "Padre");
        var child = await CreateCategoryAsync(admin, "Hijo", parent["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Agua", categoryId: child["id"]!.GetValue<Guid>());

        var withChild = await admin.DeleteAsync($"/api/v1/categories/{parent["id"]!.GetValue<Guid>()}");
        withChild.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(withChild)).ShouldBe("CATEGORY_NOT_EMPTY");
        (await CodeOf(await admin.DeleteAsync($"/api/v1/categories/{child["id"]!.GetValue<Guid>()}"))).ShouldBe("CATEGORY_NOT_EMPTY");

        var empty = await CreateCategoryAsync(admin, "Vacía");
        (await admin.DeleteAsync($"/api/v1/categories/{empty["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadAsync(await admin.GetAsync("/api/v1/categories")))["data"]!.AsArray().Count.ShouldBe(2);
    }

    // ----- updates, archive, delete -------------------------------------------------------------------------------------

    [Fact]
    public async Task Patching_a_product_requires_if_match_and_detects_stale_versions()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", sku: "AG-1");
        var url = $"/api/v1/products/{product["id"]!.GetValue<Guid>()}";

        (await admin.PatchAsJsonAsync(url, new { name = "Agua 600" }, Json)).StatusCode.ShouldBe((HttpStatusCode)428);

        var patched = await PatchAsync(admin, url, new { name = "Agua 600", brand = "Cristal", variant = new { sku = "AG-2" } }, "\"1\"");
        patched.StatusCode.ShouldBe(HttpStatusCode.OK, await patched.Content.ReadAsStringAsync());
        patched.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var body = await ReadAsync(patched);
        body["name"]!.GetValue<string>().ShouldBe("Agua 600");
        body["brand"]!.GetValue<string>().ShouldBe("Cristal");
        body["variant"]!["sku"]!.GetValue<string>().ShouldBe("AG-2");

        (await PatchAsync(admin, url, new { name = "x" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        // An explicit null clears; absence leaves it.
        var cleared = await ReadAsync(await PatchAsync(admin, url, new { brand = (string?)null }, "\"2\""));
        cleared["brand"].ShouldBeNull();
        cleared["name"]!.GetValue<string>().ShouldBe("Agua 600");
    }

    [Fact]
    public async Task Changing_the_sku_to_an_existing_one_conflicts()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Uno", sku: "A-1");
        var two = await CreateProductAsync(admin, "Dos", sku: "A-2");

        var response = await PatchAsync(admin, $"/api/v1/products/{two["id"]!.GetValue<Guid>()}", new { variant = new { sku = "a-1" } }, "\"1\"");

        (await CodeOf(response)).ShouldBe("SKU_TAKEN");
    }

    [Fact]
    public async Task Barcodes_can_be_replaced_through_the_patch()
    {
        var admin = await CreateAdminClientAsync();
        var first = await CreateProductAsync(admin, "Uno", barcodes: [Gaseosa]);
        await CreateProductAsync(admin, "Dos", barcodes: [OtherEan]);
        var url = $"/api/v1/products/{first["id"]!.GetValue<Guid>()}";

        var taken = await PatchAsync(admin, url, new { variant = new { barcodes = new[] { new { code = OtherEan } } } }, "\"1\"");
        (await CodeOf(taken)).ShouldBe("BARCODE_TAKEN");

        var replaced = await PatchAsync(admin, url, new { variant = new { barcodes = new[] { new { code = "96385074" } } } }, "\"1\"");
        replaced.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(replaced))["variant"]!["barcodes"]!.AsArray().Select(b => b!["code"]!.GetValue<string>()).ShouldBe(["96385074"]);
    }

    [Fact]
    public async Task Archiving_a_product_hides_it_from_the_pos_but_keeps_it_listed_and_restore_brings_it_back()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Café molido", barcodes: [Gaseosa]);
        var id = product["id"]!.GetValue<Guid>();

        var archived = await admin.PostAsync($"/api/v1/products/{id}/archive", null);
        archived.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(archived))["status"]!.GetValue<string>().ShouldBe("ARCHIVED");
        (await admin.PostAsync($"/api/v1/products/{id}/archive", null)).StatusCode.ShouldBe(HttpStatusCode.OK); // idempotent

        (await admin.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadAsync(await admin.GetAsync("/api/v1/pos/search?q=cafe")))["data"]!.AsArray().ShouldBeEmpty();
        (await ReadAsync(await admin.GetAsync("/api/v1/products?filter[status]=archived")))["data"]!.AsArray().Count.ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.archived'")).ShouldBe(1);

        (await admin.PostAsync($"/api/v1/products/{id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_deleted_product_frees_its_sku_and_barcodes()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Viejo", sku: "OLD-1", barcodes: [Gaseosa]);

        (await admin.DeleteAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var reuse = await CreateProductAsync(admin, "Nuevo", sku: "OLD-1", barcodes: [Gaseosa]);
        reuse["variant"]!["sku"]!.GetValue<string>().ShouldBe("OLD-1");
    }

    [Fact]
    public async Task Products_are_listed_with_cursor_pagination_and_filters()
    {
        var admin = await CreateAdminClientAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        var sub = await CreateCategoryAsync(admin, "Gaseosas", bebidas["id"]!.GetValue<Guid>());
        foreach (var name in new[] { "Agua", "Cola", "Fanta", "Pan" })
        {
            await CreateProductAsync(admin, name, categoryId: name == "Pan" ? null : sub["id"]!.GetValue<Guid>());
        }

        var page1 = await ReadAsync(await admin.GetAsync("/api/v1/products?limit=3"));
        page1["data"]!.AsArray().Select(p => p!["name"]!.GetValue<string>()).ShouldBe(["Agua", "Cola", "Fanta"]);
        var cursor = page1["next_cursor"]!.GetValue<string>();
        var page2 = await ReadAsync(await admin.GetAsync($"/api/v1/products?limit=3&cursor={cursor}"));
        page2["data"]!.AsArray().Select(p => p!["name"]!.GetValue<string>()).ShouldBe(["Pan"]);
        page2["next_cursor"].ShouldBeNull();

        var byCategory = await ReadAsync(await admin.GetAsync($"/api/v1/products?filter[category]={bebidas["id"]!.GetValue<Guid>()}"));
        byCategory["data"]!.AsArray().Count.ShouldBe(3);
        (await ReadAsync(await admin.GetAsync("/api/v1/products?q=FAN")))["data"]!.AsArray().Single()!["name"]!.GetValue<string>().ShouldBe("Fanta");
    }

    // ----- prices -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_price_keeps_history_audits_before_and_after_and_publishes_an_event()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Gaseosa 400 ml", price: "3500.0000", cost: "2100.0000");
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        var response = await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "3800.0000", reason = "Ajuste de proveedor" }, "\"1\"");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var variant = await ReadAsync(response);
        variant["price"]!.GetValue<string>().ShouldBe("3800.0000");
        variant["cost"]!.GetValue<string>().ShouldBe("2100.0000");

        var history = await ReadAsync(await admin.GetAsync($"/api/v1/variants/{variantId}/price-history"));
        var row = history["data"]!.AsArray().Single()!;
        (row["old_price"]!.GetValue<string>(), row["new_price"]!.GetValue<string>(), row["reason"]!.GetValue<string>()).ShouldBe(("3500.0000", "3800.0000", "Ajuste de proveedor"));
        row["changed_by"]!.GetValue<Guid>().ShouldBe((await CompleteSetupAsync()).AdminUserId);

        var audit = await ScalarAsync<string>("SELECT before::text || ' => ' || after::text FROM platform.audit_log WHERE action = 'catalog.price.changed'");
        audit.ShouldNotBeNull();
        audit.ShouldContain("3500");
        audit.ShouldContain("3800");

        (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'price.changed'"))!.ShouldContain("3800");
        // Product reads see the new price and the unchanged product version.
        (await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")))["variant"]!["price"]!.GetValue<string>().ShouldBe("3800.0000");
    }

    [Fact]
    public async Task Cost_only_changes_are_history_and_unchanged_values_are_not()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", price: "1000.0000", cost: "500.0000");
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        (await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "1000.0000", cost = "600.0000" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "1000.0000", cost = "600.0000" }, "\"2\"")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ScalarAsync<long>("SELECT count(*) FROM catalog.price_history")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'price.changed'")).ShouldBe(1);
    }

    [Fact]
    public async Task The_price_endpoint_validates_version_zero_prices_and_permission()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", price: "1000.0000");
        var url = $"/api/v1/variants/{product["variant"]!["id"]!.GetValue<Guid>()}/price";

        (await PutAsync(admin, url, new { price = "1" }, null)).StatusCode.ShouldBe((HttpStatusCode)428);
        (await PutAsync(admin, url, new { price = "1" }, "\"7\"")).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await CodeOf(await PutAsync(admin, url, new { price = "0" }, "\"1\""))).ShouldBe("ZERO_PRICE_NOT_ALLOWED");
        (await PutAsync(admin, $"/api/v1/variants/{Guid.NewGuid()}/price", new { price = "1" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var cashier = await CreateCashierClientAsync();
        (await PutAsync(cashier.Client, url, new { price = "1" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var (supervisor, _) = await CreateSupervisorClientAsync();
        (await PutAsync(supervisor, url, new { price = "1200.0000" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_supervisor_override_authorizes_the_price_change_of_a_cashier_without_the_permission()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", price: "1000.0000");
        var url = $"/api/v1/variants/{product["variant"]!["id"]!.GetValue<Guid>()}/price";
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();

        var grant = await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { permission = "catalog.prices.update", supervisor_username = supervisor.Username, pin = supervisor.Pin }, Json);
        grant.StatusCode.ShouldBe(HttpStatusCode.OK, await grant.Content.ReadAsStringAsync());
        var token = (await ReadAsync(grant))["override_token"]!.GetValue<string>();

        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(new { price = "1100.0000" }, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        request.Headers.Add("X-Override-Token", token);
        (await cashier.Client.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.price.changed' AND authorized_by IS NOT NULL")).ShouldBe(1);
    }

    // ----- permissions and contracts ------------------------------------------------------------------------------------

    [Fact]
    public async Task Cashiers_read_the_catalog_but_cannot_change_it()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua");
        var cashier = await CreateCashierClientAsync();

        (await cashier.Client.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await cashier.Client.GetAsync("/api/v1/categories")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await cashier.Client.PostAsJsonAsync("/api/v1/products", new { name = "X", variant = new { price = "1" } }, Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.PostAsJsonAsync("/api/v1/categories", new { name = "X" }, Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.PostAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}/archive", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.GetAsync("/api/v1/imports/templates/products.csv")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_catalog_reader_contract_serves_variants_inside_another_modules_transaction()
    {
        var admin = await CreateAdminClientAsync();
        var category = await CreateCategoryAsync(admin, "Bebidas");
        var product = await CreateProductAsync(admin, "Gaseosa", sku: "BEB-0042", categoryId: category["id"]!.GetValue<Guid>(), barcodes: [Gaseosa], price: "3500.0000", cost: "2100.0000");
        var archived = await CreateProductAsync(admin, "Vieja", sku: "OLD-1");
        await admin.PostAsync($"/api/v1/products/{archived["id"]!.GetValue<Guid>()}/archive", null);
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var reader = sp.GetRequiredService<ICatalogReader>();

            var variant = await reader.GetVariantAsync(variantId);
            variant.ShouldNotBeNull();
            (variant.Sku, variant.DisplayName, variant.Price, variant.Cost, variant.TrackStock, variant.IsActive, variant.CategoryId).ShouldBe(("BEB-0042", "Gaseosa", 3500m, 2100m, true, true, category["id"]!.GetValue<Guid>()));
            variant.ProductId.ShouldBe(product["id"]!.GetValue<Guid>());

            var batch = await reader.GetVariantsAsync([variantId, archived["variant"]!["id"]!.GetValue<Guid>(), Guid.NewGuid()]);
            batch.Count.ShouldBe(2);
            batch[archived["variant"]!["id"]!.GetValue<Guid>()].IsActive.ShouldBeFalse();

            (await reader.FindByCodeAsync(Gaseosa)).Match!.MatchedBy.ShouldBe(CodeMatch.Barcode);
            (await reader.FindByCodeAsync("beb-0042")).Match!.MatchedBy.ShouldBe(CodeMatch.Sku);
            (await reader.FindByCodeAsync("nope")).Match.ShouldBeNull();
            (await reader.GetVariantAsync(Guid.NewGuid())).ShouldBeNull();
        });
    }
}
