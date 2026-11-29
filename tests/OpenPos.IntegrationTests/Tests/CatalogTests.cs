// SPDX-License-Identifier: AGPL-3.0-or-later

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

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal("\"1\"", response.Headers.ETag!.Tag);
        var product = await ReadAsync(response);
        Assert.Equal("UNIT", product["sell_by"]!.GetValue<string>());
        Assert.Equal("ACTIVE", product["status"]!.GetValue<string>());
        Assert.Null(product["tax_profile_id"]);
        var variant = product["variant"]!;
        Assert.Equal("BEB-0042", variant["sku"]!.GetValue<string>());
        Assert.Equal("3500.0000", variant["price"]!.GetValue<string>());
        Assert.Equal("2100.0000", variant["cost"]!.GetValue<string>());
        Assert.Equal("12.000", variant["low_stock_threshold"]!.GetValue<string>());
        Assert.Equal(Gaseosa, variant["barcodes"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("EAN13", variant["barcodes"]![0]!["symbology"]!.GetValue<string>());

        var read = await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}"));
        Assert.Equal("Gaseosa 400 ml", read["name"]!.GetValue<string>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE is_default")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.created'")));
    }

    [Fact]
    public async Task The_client_may_supply_the_ids()
    {
        var admin = await CreateAdminClientAsync();
        var productId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();

        var response = await admin.PostAsJsonAsync("/api/v1/products", new { id = productId, name = "Offline", variant = new { id = variantId, price = "10" } }, Json);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal(productId, body["id"]!.GetValue<Guid>());
        Assert.Equal(variantId, body["variant"]!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Skus_are_generated_from_the_category_prefix_with_a_per_prefix_sequence()
    {
        var admin = await CreateAdminClientAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        var aseo = await CreateCategoryAsync(admin, "Aseo");
        Assert.Equal("BEB", bebidas["code_prefix"]!.GetValue<string>());

        Assert.Equal("BEB-0001", (await CreateProductAsync(admin, "Agua", categoryId: bebidas["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>());
        Assert.Equal("BEB-0002", (await CreateProductAsync(admin, "Jugo", categoryId: bebidas["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>());
        Assert.Equal("ASE-0001", (await CreateProductAsync(admin, "Jabón", categoryId: aseo["id"]!.GetValue<Guid>()))["variant"]!["sku"]!.GetValue<string>());
        Assert.Equal("GEN-0001", (await CreateProductAsync(admin, "Sin categoría"))["variant"]!["sku"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_generated_sku_skips_numbers_taken_by_hand()
    {
        var admin = await CreateAdminClientAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        await CreateProductAsync(admin, "Manual", sku: "BEB-0001", categoryId: bebidas["id"]!.GetValue<Guid>());

        var next = await CreateProductAsync(admin, "Auto", categoryId: bebidas["id"]!.GetValue<Guid>());

        Assert.Equal("BEB-0002", next["variant"]!["sku"]!.GetValue<string>());
    }

    [Fact]
    public async Task Skus_are_unique_ignoring_case()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Uno", sku: "ABC-1");

        var duplicate = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Dos", variant = new { sku = "abc-1", price = "5" } }, Json);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("SKU_TAKEN", (await CodeOf(duplicate)));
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

        var tasks = new[] { Post("A"), Post("B") }.Select(task => Task.Run(() => task)).ToArray();
        gate.SetResult();
        var codes = await Task.WhenAll(tasks);

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, codes.Order());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE lower(sku) = 'race-1'")));
    }

    [Fact]
    public async Task A_duplicate_barcode_is_rejected_with_the_sku_that_owns_it()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Gaseosa", sku: "BEB-0042", barcodes: [Gaseosa]);

        var response = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Otra", variant = new { price = "5", barcodes = new[] { new { code = Gaseosa } } } }, Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("BARCODE_TAKEN", problem["code"]!.GetValue<string>());
        Assert.Contains("BEB-0042", problem["detail"]!.GetValue<string>());
        Assert.Equal("BEB-0042", problem["sku"]!.GetValue<string>());
    }

    [Fact]
    public async Task Barcode_checksums_are_validated_and_scale_codes_are_stored_as_internal()
    {
        var admin = await CreateAdminClientAsync();

        var bad = await admin.PostAsJsonAsync("/api/v1/products", new { name = "X", variant = new { price = "5", barcodes = new[] { new { code = "7702004003509" } } } }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal("BARCODE_CHECKSUM_INVALID", (await CodeOf(bad)));

        var ok = await admin.PostAsJsonAsync(
            "/api/v1/products",
            new { name = "Queso", sell_by = "WEIGHT", variant = new { price = "30000", barcodes = new object[] { new { code = "96385074" }, new { code = "2012345", symbology = "INTERNAL" } } } },
            Json);
        Assert.True(HttpStatusCode.Created == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "EAN8", "INTERNAL" }, (await ReadAsync(ok))["variant"]!["barcodes"]!.AsArray().Select(node => node!["symbology"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Zero_prices_need_allow_zero_price_and_negative_prices_are_rejected()
    {
        var admin = await CreateAdminClientAsync();

        var zero = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Gratis", variant = new { price = "0" } }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, zero.StatusCode);
        Assert.Equal("ZERO_PRICE_NOT_ALLOWED", (await CodeOf(zero)));

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/products", new { name = "Promo", allow_zero_price = true, variant = new { price = "0" } }, Json)).StatusCode);
        Assert.Contains((await admin.PostAsJsonAsync("/api/v1/products", new { name = "Neg", variant = new { price = "-1" } }, Json)).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
    }

    [Fact]
    public async Task Weight_products_accept_only_weight_units()
    {
        var admin = await CreateAdminClientAsync();

        var bad = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Queso", sell_by = "WEIGHT", uom = "unit", variant = new { price = "5" } }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await CreateProductAsync(admin, "Queso", sellBy: "WEIGHT", uom: "lb");
        Assert.Equal("lb", ok["uom"]!.GetValue<string>());
        Assert.Equal("kg", (await CreateProductAsync(admin, "Leche", sellBy: "WEIGHT"))["uom"]!.GetValue<string>());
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
            Assert.Equal(level, created["depth"]!.GetValue<int>());
            parent = created["id"]!.GetValue<Guid>();
        }

        var fifth = await admin.PostAsJsonAsync("/api/v1/categories", new { name = "Nivel 5", parent_id = parent }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, fifth.StatusCode);
        Assert.Equal("CATEGORY_DEPTH_EXCEEDED", (await CodeOf(fifth)));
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
        Assert.Equal(HttpStatusCode.BadRequest, cycle.StatusCode);

        // A has height 3; under Z (level 3) it would reach level 6.
        var deep = await PatchAsync(admin, $"/api/v1/categories/{a["id"]!.GetValue<Guid>()}", new { parent_id = z["id"]!.GetValue<Guid>() }, "\"1\"");
        Assert.Equal("CATEGORY_DEPTH_EXCEEDED", (await CodeOf(deep)));

        var ok = await PatchAsync(admin, $"/api/v1/categories/{c["id"]!.GetValue<Guid>()}", new { parent_id = (Guid?)null }, "\"1\"");
        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(1, (await ReadAsync(ok))["depth"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_category_with_products_or_subcategories_cannot_be_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var parent = await CreateCategoryAsync(admin, "Padre");
        var child = await CreateCategoryAsync(admin, "Hijo", parent["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Agua", categoryId: child["id"]!.GetValue<Guid>());

        var withChild = await admin.DeleteAsync($"/api/v1/categories/{parent["id"]!.GetValue<Guid>()}");
        Assert.Equal(HttpStatusCode.Conflict, withChild.StatusCode);
        Assert.Equal("CATEGORY_NOT_EMPTY", (await CodeOf(withChild)));
        Assert.Equal("CATEGORY_NOT_EMPTY", (await CodeOf(await admin.DeleteAsync($"/api/v1/categories/{child["id"]!.GetValue<Guid>()}"))));

        var empty = await CreateCategoryAsync(admin, "Vacía");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/categories/{empty["id"]!.GetValue<Guid>()}")).StatusCode);
        Assert.Equal(2, (await ReadAsync(await admin.GetAsync("/api/v1/categories")))["data"]!.AsArray().Count);
    }

    // ----- updates, archive, delete -------------------------------------------------------------------------------------

    [Fact]
    public async Task Patching_a_product_requires_if_match_and_detects_stale_versions()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", sku: "AG-1");
        var url = $"/api/v1/products/{product["id"]!.GetValue<Guid>()}";

        Assert.Equal((HttpStatusCode)428, (await admin.PatchAsJsonAsync(url, new { name = "Agua 600" }, Json)).StatusCode);

        var patched = await PatchAsync(admin, url, new { name = "Agua 600", brand = "Cristal", variant = new { sku = "AG-2" } }, "\"1\"");
        Assert.True(HttpStatusCode.OK == patched.StatusCode, await patched.Content.ReadAsStringAsync());
        Assert.Equal("\"2\"", patched.Headers.ETag!.Tag);
        var body = await ReadAsync(patched);
        Assert.Equal("Agua 600", body["name"]!.GetValue<string>());
        Assert.Equal("Cristal", body["brand"]!.GetValue<string>());
        Assert.Equal("AG-2", body["variant"]!["sku"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PatchAsync(admin, url, new { name = "x" }, "\"1\"")).StatusCode);

        // An explicit null clears; absence leaves it.
        var cleared = await ReadAsync(await PatchAsync(admin, url, new { brand = (string?)null }, "\"2\""));
        Assert.Null(cleared["brand"]);
        Assert.Equal("Agua 600", cleared["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Changing_the_sku_to_an_existing_one_conflicts()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Uno", sku: "A-1");
        var two = await CreateProductAsync(admin, "Dos", sku: "A-2");

        var response = await PatchAsync(admin, $"/api/v1/products/{two["id"]!.GetValue<Guid>()}", new { variant = new { sku = "a-1" } }, "\"1\"");

        Assert.Equal("SKU_TAKEN", (await CodeOf(response)));
    }

    [Fact]
    public async Task Barcodes_can_be_replaced_through_the_patch()
    {
        var admin = await CreateAdminClientAsync();
        var first = await CreateProductAsync(admin, "Uno", barcodes: [Gaseosa]);
        await CreateProductAsync(admin, "Dos", barcodes: [OtherEan]);
        var url = $"/api/v1/products/{first["id"]!.GetValue<Guid>()}";

        var taken = await PatchAsync(admin, url, new { variant = new { barcodes = new[] { new { code = OtherEan } } } }, "\"1\"");
        Assert.Equal("BARCODE_TAKEN", (await CodeOf(taken)));

        var replaced = await PatchAsync(admin, url, new { variant = new { barcodes = new[] { new { code = "96385074" } } } }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal(new[] { "96385074" }, (await ReadAsync(replaced))["variant"]!["barcodes"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Archiving_a_product_hides_it_from_the_pos_but_keeps_it_listed_and_restore_brings_it_back()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Café molido", barcodes: [Gaseosa]);
        var id = product["id"]!.GetValue<Guid>();

        var archived = await admin.PostAsync($"/api/v1/products/{id}/archive", null);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        Assert.Equal("ARCHIVED", (await ReadAsync(archived))["status"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/products/{id}/archive", null)).StatusCode); // idempotent

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}")).StatusCode);
        Assert.Empty((await ReadAsync(await admin.GetAsync("/api/v1/pos/search?q=cafe")))["data"]!.AsArray());
        Assert.Single((await ReadAsync(await admin.GetAsync("/api/v1/products?filter[status]=archived")))["data"]!.AsArray());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.archived'")));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/products/{id}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/pos/lookup?code={Gaseosa}")).StatusCode);
    }

    [Fact]
    public async Task A_deleted_product_frees_its_sku_and_barcodes()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Viejo", sku: "OLD-1", barcodes: [Gaseosa]);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode);
        var reuse = await CreateProductAsync(admin, "Nuevo", sku: "OLD-1", barcodes: [Gaseosa]);
        Assert.Equal("OLD-1", reuse["variant"]!["sku"]!.GetValue<string>());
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
        Assert.Equal(new[] { "Agua", "Cola", "Fanta" }, page1["data"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        var cursor = page1["next_cursor"]!.GetValue<string>();
        var page2 = await ReadAsync(await admin.GetAsync($"/api/v1/products?limit=3&cursor={cursor}"));
        Assert.Equal(new[] { "Pan" }, page2["data"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Null(page2["next_cursor"]);

        var byCategory = await ReadAsync(await admin.GetAsync($"/api/v1/products?filter[category]={bebidas["id"]!.GetValue<Guid>()}"));
        Assert.Equal(3, byCategory["data"]!.AsArray().Count);
        Assert.Equal("Fanta", (await ReadAsync(await admin.GetAsync("/api/v1/products?q=FAN")))["data"]!.AsArray().Single()!["name"]!.GetValue<string>());
    }

    // ----- prices -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_price_keeps_history_audits_before_and_after_and_publishes_an_event()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Gaseosa 400 ml", price: "3500.0000", cost: "2100.0000");
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        var response = await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "3800.0000", reason = "Ajuste de proveedor" }, "\"1\"");

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal("\"2\"", response.Headers.ETag!.Tag);
        var variant = await ReadAsync(response);
        Assert.Equal("3800.0000", variant["price"]!.GetValue<string>());
        Assert.Equal("2100.0000", variant["cost"]!.GetValue<string>());

        var history = await ReadAsync(await admin.GetAsync($"/api/v1/variants/{variantId}/price-history"));
        var row = history["data"]!.AsArray().Single()!;
        Assert.Equal(("3500.0000", "3800.0000", "Ajuste de proveedor"), (row["old_price"]!.GetValue<string>(), row["new_price"]!.GetValue<string>(), row["reason"]!.GetValue<string>()));
        Assert.Equal((await CompleteSetupAsync()).AdminUserId, row["changed_by"]!.GetValue<Guid>());

        var audit = await ScalarAsync<string>("SELECT before::text || ' => ' || after::text FROM platform.audit_log WHERE action = 'catalog.price.changed'");
        Assert.NotNull(audit);
        Assert.Contains("3500", audit);
        Assert.Contains("3800", audit);

        Assert.Contains("3800", (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'price.changed'"))!);
        // Product reads see the new price and the unchanged product version.
        Assert.Equal("3800.0000", (await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")))["variant"]!["price"]!.GetValue<string>());
    }

    [Fact]
    public async Task Cost_only_changes_are_history_and_unchanged_values_are_not()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", price: "1000.0000", cost: "500.0000");
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "1000.0000", cost = "600.0000" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, $"/api/v1/variants/{variantId}/price", new { price = "1000.0000", cost = "600.0000" }, "\"2\"")).StatusCode);

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.price_history")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'price.changed'")));
    }

    [Fact]
    public async Task The_price_endpoint_validates_version_zero_prices_and_permission()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua", price: "1000.0000");
        var url = $"/api/v1/variants/{product["variant"]!["id"]!.GetValue<Guid>()}/price";

        Assert.Equal((HttpStatusCode)428, (await PutAsync(admin, url, new { price = "1" }, null)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PutAsync(admin, url, new { price = "1" }, "\"7\"")).StatusCode);
        Assert.Equal("ZERO_PRICE_NOT_ALLOWED", (await CodeOf(await PutAsync(admin, url, new { price = "0" }, "\"1\""))));
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"/api/v1/variants/{Guid.NewGuid()}/price", new { price = "1" }, "\"1\"")).StatusCode);

        var cashier = await CreateCashierClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(cashier.Client, url, new { price = "1" }, "\"1\"")).StatusCode);

        var (supervisor, _) = await CreateSupervisorClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(supervisor, url, new { price = "1200.0000" }, "\"1\"")).StatusCode);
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
        Assert.True(HttpStatusCode.OK == grant.StatusCode, await grant.Content.ReadAsStringAsync());
        var token = (await ReadAsync(grant))["override_token"]!.GetValue<string>();

        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(new { price = "1100.0000" }, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        request.Headers.Add("X-Override-Token", token);
        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.SendAsync(request)).StatusCode);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.price.changed' AND authorized_by IS NOT NULL")));
    }

    // ----- permissions and contracts ------------------------------------------------------------------------------------

    [Fact]
    public async Task Cashiers_read_the_catalog_but_cannot_change_it()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua");
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.GetAsync("/api/v1/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsJsonAsync("/api/v1/products", new { name = "X", variant = new { price = "1" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsJsonAsync("/api/v1/categories", new { name = "X" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}/archive", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/imports/templates/products.csv")).StatusCode);
    }

    [Fact]
    public async Task A_cashier_who_patches_a_product_gets_403_naming_the_permission_and_the_attempt_is_audited()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua");
        var cashier = await CreateCashierClientAsync();
        var id = product["id"]!.GetValue<Guid>();

        var response = await PatchAsync(cashier.Client, $"/api/v1/products/{id}", new { name = "Agua cara" }, "\"1\"");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("FORBIDDEN", body["code"]!.GetValue<string>());
        Assert.Equal("catalog.products.update", body["detail"]!.GetValue<string>());
        var denied = await DeniedAuditAsync("FORBIDDEN");
        Assert.Equal("catalog.products.update", denied!["permission"]!.GetValue<string>());
        Assert.False(denied["is_sensitive"]!.GetValue<bool>());
        Assert.Equal("PATCH /api/v1/products/{id}", denied["route"]!.GetValue<string>());
        Assert.Equal(cashier.User.Id, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'security.permission_denied'"));
        Assert.Equal("Agua", await ScalarAsync<string>("SELECT name FROM catalog.products WHERE id = @id", ("id", id)));
    }

    [Fact]
    public async Task Patching_a_product_with_price_or_cost_is_rejected_pointing_to_the_price_endpoint()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Agua");
        var url = $"/api/v1/products/{product["id"]!.GetValue<Guid>()}";

        var topLevel = await PatchAsync(admin, url, new { name = "Agua 600", price = "9999.0000" }, "\"1\"");
        var nested = await PatchAsync(admin, url, new { variant = new { cost = "5.0000" } }, "\"1\"");

        Assert.Equal(HttpStatusCode.BadRequest, topLevel.StatusCode);
        var body = await ReadAsync(topLevel);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        Assert.Equal("price", body["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Contains("PUT /variants/{id}/price", body["detail"]!.GetValue<string>());
        Assert.Equal("variant.cost", (await ReadAsync(nested))["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal("Agua", await ScalarAsync<string>("SELECT name FROM catalog.products WHERE id = @id", ("id", product["id"]!.GetValue<Guid>())));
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
            Assert.NotNull(variant);
            Assert.Equal(("BEB-0042", "Gaseosa", 3500m, 2100m, true, true, category["id"]!.GetValue<Guid>()), (variant.Sku, variant.DisplayName, variant.Price, variant.Cost, variant.TrackStock, variant.IsActive, variant.CategoryId));
            Assert.Equal(product["id"]!.GetValue<Guid>(), variant.ProductId);

            var batch = await reader.GetVariantsAsync([variantId, archived["variant"]!["id"]!.GetValue<Guid>(), Guid.NewGuid()]);
            Assert.Equal(2, batch.Count);
            Assert.False(batch[archived["variant"]!["id"]!.GetValue<Guid>()].IsActive);

            Assert.Equal(CodeMatch.Barcode, (await reader.FindByCodeAsync(Gaseosa)).Match!.MatchedBy);
            Assert.Equal(CodeMatch.Sku, (await reader.FindByCodeAsync("beb-0042")).Match!.MatchedBy);
            Assert.Null((await reader.FindByCodeAsync("nope")).Match);
            Assert.Null((await reader.GetVariantAsync(Guid.NewGuid())));
        });
    }
}
