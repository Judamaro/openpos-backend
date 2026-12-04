// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-02: option axes, variants per combination, generation, re-combination, archive/restore/default, POS exposure, CSV export and import rejection.</summary>
[Collection(ApiCollection.Name)]
public sealed class CatalogVariantsTests(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    private static object TallaColor(string[]? tallas = null, string[]? colores = null) => new
    {
        options = new object[]
        {
            new { name = "Talla", values = (tallas ?? ["S", "M"]).Select(value => new { value }).ToArray() },
            new { name = "Color", values = (colores ?? ["Rojo", "Azul"]).Select(value => new { value }).ToArray() },
        },
    };

    private async Task<JsonNode> ProductWithOptionsAsync(HttpClient admin, string name = "Camiseta", string sku = "CAM-0001", object? options = null, string price = "25000.0000")
    {
        var product = await CreateProductAsync(admin, name, price: price, sku: sku);
        var response = await PutAsync(admin, $"/api/v1/products/{product["id"]!.GetValue<Guid>()}/options", options ?? TallaColor(), ETagOf(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}")));
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private static string Url(JsonNode product, string suffix = "") => $"/api/v1/products/{product["id"]!.GetValue<Guid>()}{suffix}";

    private static Dictionary<string, string> Values(JsonNode variant) =>
        variant["option_values"]!.AsArray().ToDictionary(node => node!["option"]!.GetValue<string>(), node => node!["value"]!.GetValue<string>());

    private async Task<JsonNode> AddVariantAsync(HttpClient admin, JsonNode product, string talla, string color, string? sku = null, string price = "26000.0000")
    {
        var response = await admin.PostAsJsonAsync(Url(product, "/variants"), new { sku, price, cost = "9000.0000", option_values = new Dictionary<string, string> { ["Talla"] = talla, ["Color"] = color } }, Json);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private async Task<JsonNode> GetProductAsync(HttpClient admin, JsonNode product) => await ReadAsync(await admin.GetAsync(Url(product)));

    private static JsonNode VariantOf(JsonNode product, string suffix) => product["variants"]!.AsArray().Single(node => node!["name_suffix"]?.GetValue<string>() == suffix)!;

    // ----- options ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Defining_the_options_gives_the_default_variant_the_first_value_of_each_axis_and_bumps_the_version()
    {
        var admin = await CreateAdminClientAsync();
        var plain = await CreateProductAsync(admin, "Camiseta", sku: "CAM-0001");
        Assert.Empty(plain["options"]!.AsArray());
        Assert.Single(plain["variants"]!.AsArray());

        var response = await PutAsync(admin, Url(plain, "/options"), TallaColor(), "\"1\"");

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal("\"2\"", ETagOf(response));
        var product = await ReadAsync(response);
        Assert.Equal(["Talla", "Color"], product["options"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal([1, 2], product["options"]!.AsArray().Select(node => node!["position"]!.GetValue<int>()));
        Assert.Equal(["S", "M"], product["options"]![0]!["values"]!.AsArray().Select(node => node!["value"]!.GetValue<string>()));
        Assert.All(product["options"]!.AsArray().SelectMany(node => node!["values"]!.AsArray()), value => Assert.NotEqual(Guid.Empty, value!["id"]!.GetValue<Guid>()));
        var variant = product["variant"]!;
        Assert.Equal("S / Rojo", variant["name_suffix"]!.GetValue<string>());
        Assert.Equal(new Dictionary<string, string> { ["Talla"] = "S", ["Color"] = "Rojo" }, Values(variant));
        Assert.True(variant["option_values"]![0]!["option_id"]!.GetValue<Guid>() == product["options"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(product["variant"]!["id"]!.GetValue<Guid>(), product["variants"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.updated' AND payload::text LIKE '%options%'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.product.options_updated'"));
    }

    [Fact]
    public async Task The_options_require_if_match_and_a_current_version()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Camiseta");

        Assert.Equal(HttpStatusCode.PreconditionRequired, (await PutAsync(admin, Url(product, "/options"), TallaColor(), null)).StatusCode);
        var stale = await PutAsync(admin, Url(product, "/options"), TallaColor(), "\"7\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("VERSION_MISMATCH", await CodeOf(stale));
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"/api/v1/products/{Guid.NewGuid()}/options", TallaColor(), "\"1\"")).StatusCode);
    }

    [Fact]
    public async Task Options_are_validated()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Camiseta");
        var url = Url(product, "/options");

        async Task<HttpStatusCode> Put(object body) => (await PutAsync(admin, url, body, "\"1\"")).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Put(new { options = new object[] { new { name = "", values = new[] { new { value = "S" } } } } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(new { options = new object[] { new { name = "Talla", values = Array.Empty<object>() } } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(new { options = new object[] { new { name = "Talla", values = new[] { new { value = "S" }, new { value = "s" } } } } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(new { options = new object[] { new { name = "Talla", values = new[] { new { value = "S" } } }, new { name = "TALLA", values = new[] { new { value = "S" } } } } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(new { options = "ABCD".Select(letter => new { name = letter.ToString(), values = new[] { new { value = "x" } } }).ToArray() }));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_options"));
    }

    [Fact]
    public async Task Once_defined_the_axes_are_locked_but_names_and_values_can_change()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var talla = product["options"]![0]!;
        var color = product["options"]![1]!;
        var url = Url(product, "/options");
        var version = ETagOf(await admin.GetAsync(Url(product)));

        // A third axis, one axis less and the axes in another order: OPTIONS_LOCKED.
        var added = await PutAsync(admin, url, new { options = new object[] { new { id = talla["id"], name = "Talla", values = talla["values"] }, new { id = color["id"], name = "Color", values = color["values"] }, new { name = "Material", values = new[] { new { value = "Algodón" } } } } }, version);
        Assert.Equal((HttpStatusCode.Conflict, "OPTIONS_LOCKED"), (added.StatusCode, await CodeOf(added)));
        var fewer = await PutAsync(admin, url, new { options = new object[] { new { id = talla["id"], name = "Talla", values = talla["values"] } } }, version);
        Assert.Equal("OPTIONS_LOCKED", await CodeOf(fewer));
        var swapped = await PutAsync(admin, url, new { options = new object[] { new { id = color["id"], name = "Color", values = color["values"] }, new { id = talla["id"], name = "Talla", values = talla["values"] } } }, version);
        Assert.Equal("OPTIONS_LOCKED", await CodeOf(swapped));

        // Rename an axis and a value, add a value and reorder: allowed.
        var s = talla["values"]![0]!;
        var m = talla["values"]![1]!;
        var changed = await PutAsync(
            admin,
            url,
            new
            {
                options = new object[]
                {
                    new { id = talla["id"], name = "Tamaño", values = new object[] { new { id = m["id"], value = "Mediana" }, new { id = s["id"], value = "S" }, new { value = "L" } } },
                    new { id = color["id"], name = "Color", values = color["values"] },
                },
            },
            version);
        Assert.True(HttpStatusCode.OK == changed.StatusCode, await changed.Content.ReadAsStringAsync());
        var after = await ReadAsync(changed);
        Assert.Equal("Tamaño", after["options"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(["Mediana", "S", "L"], after["options"]![0]!["values"]!.AsArray().Select(node => node!["value"]!.GetValue<string>()));
        Assert.Equal(m["id"]!.GetValue<Guid>(), after["options"]![0]!["values"]![0]!["id"]!.GetValue<Guid>());
        // The default variant (S / Rojo) shows the new axis name.
        Assert.Equal("S / Rojo", after["variant"]!["name_suffix"]!.GetValue<string>());
        Assert.Equal("Tamaño", after["variant"]!["option_values"]![0]!["option"]!.GetValue<string>());
    }

    [Fact]
    public async Task Renaming_a_value_rewrites_the_suffix_of_its_variants()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        await AddVariantAsync(admin, product, "M", "Azul");
        var current = await GetProductAsync(admin, product);
        var rojo = current["options"]![1]!["values"]![0]!;

        var response = await PutAsync(
            admin,
            Url(product, "/options"),
            new { options = new object[] { new { id = current["options"]![0]!["id"], name = "Talla", values = current["options"]![0]!["values"] }, new { id = current["options"]![1]!["id"], name = "Color", values = new object[] { new { id = rojo["id"], value = "Carmesí" }, new { id = current["options"]![1]!["values"]![1]!["id"], value = "Azul" } } } } },
            ETagOf(await admin.GetAsync(Url(product))));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await ReadAsync(response);
        Assert.Equal(["S / Carmesí", "M / Azul"], after["variants"]!.AsArray().Select(node => node!["name_suffix"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Removing_a_value_in_use_fails_and_removing_an_unused_one_works()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var talla = product["options"]![0]!;
        var color = product["options"]![1]!;

        // The default variant is "S / Rojo".
        var inUse = await PutAsync(admin, Url(product, "/options"), new { options = new object[] { new { id = talla["id"], name = "Talla", values = talla["values"] }, new { id = color["id"], name = "Color", values = new[] { color["values"]![1] } } } }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal((HttpStatusCode.Conflict, "OPTION_VALUE_IN_USE"), (inUse.StatusCode, await CodeOf(inUse)));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_option_values v JOIN catalog.product_options o ON o.id = v.option_id WHERE o.name = 'Color'"));

        var unused = await PutAsync(admin, Url(product, "/options"), new { options = new object[] { new { id = talla["id"], name = "Talla", values = new[] { talla["values"]![0] } }, new { id = color["id"], name = "Color", values = color["values"] } } }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal(HttpStatusCode.OK, unused.StatusCode);
        Assert.Equal(["S"], (await ReadAsync(unused))["options"]![0]!["values"]!.AsArray().Select(node => node!["value"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Options_can_be_removed_only_while_the_product_has_one_variant()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);

        var removed = await PutAsync(admin, Url(product, "/options"), new { options = Array.Empty<object>() }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var plain = await ReadAsync(removed);
        Assert.Empty(plain["options"]!.AsArray());
        Assert.Empty(plain["variant"]!["option_values"]!.AsArray());
        Assert.Null(plain["variant"]!["name_suffix"]);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_options"));

        var again = await PutAsync(admin, Url(product, "/options"), TallaColor(), ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        await AddVariantAsync(admin, product, "M", "Azul");
        var locked = await PutAsync(admin, Url(product, "/options"), new { options = Array.Empty<object>() }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal((HttpStatusCode.Conflict, "OPTIONS_LOCKED"), (locked.StatusCode, await CodeOf(locked)));
    }

    // ----- creating variants -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Creating_a_variant_derives_the_suffix_generates_the_sku_and_bumps_the_product_version()
    {
        var admin = await CreateAdminClientAsync();
        var category = await CreateCategoryAsync(admin, "Ropa");
        var plain = await CreateProductAsync(admin, "Camiseta", categoryId: category["id"]!.GetValue<Guid>());
        var product = await ReadAsync(await PutAsync(admin, Url(plain, "/options"), TallaColor(), "\"1\""));
        Assert.Equal("ROP-0001", product["variant"]!["sku"]!.GetValue<string>());
        var before = ETagOf(await admin.GetAsync(Url(product)));

        var response = await admin.PostAsJsonAsync(
            Url(product, "/variants"),
            new { price = "26000.0000", cost = "9000.0000", low_stock_threshold = "3", barcodes = new[] { new { code = "7702004003508" } }, option_values = new { talla = "m", COLOR = "azul" } },
            Json);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(Url(product), response.Headers.Location!.ToString());
        Assert.Equal("\"1\"", ETagOf(response));
        var variant = await ReadAsync(response);
        Assert.Equal("ROP-0002", variant["sku"]!.GetValue<string>());
        Assert.Equal("M / Azul", variant["name_suffix"]!.GetValue<string>());
        Assert.False(variant["is_default"]!.GetValue<bool>());
        Assert.Equal("26000.0000", variant["price"]!.GetValue<string>());
        Assert.Equal("3.000", variant["low_stock_threshold"]!.GetValue<string>());
        Assert.Equal(new Dictionary<string, string> { ["Talla"] = "M", ["Color"] = "Azul" }, Values(variant));
        Assert.NotEqual(before, ETagOf(await admin.GetAsync(Url(product))));
        var read = await GetProductAsync(admin, product);
        Assert.Equal(2, read["variants"]!.AsArray().Count);
        Assert.Equal(product["variant"]!["id"]!.GetValue<Guid>(), read["variant"]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.created'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.variant.created'"));
    }

    [Fact]
    public async Task Creating_a_variant_validates_the_option_values_money_sku_and_barcodes()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        await CreateProductAsync(admin, "Otro", sku: "TAKEN-1", barcodes: ["4006381333931"]);
        var url = Url(product, "/variants");

        async Task<(HttpStatusCode, string)> Post(object body)
        {
            var response = await admin.PostAsJsonAsync(url, body, Json);
            return (response.StatusCode, await CodeOf(response));
        }

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await Post(new { price = "1", option_values = new { Talla = "M" } }));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await Post(new { price = "1", option_values = new { Talla = "XXL", Color = "Rojo" } }));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await Post(new { price = "1", option_values = new { Talla = "M", Color = "Rojo", Material = "Lana" } }));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await Post(new { price = "-1", option_values = new { Talla = "M", Color = "Rojo" } }));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ZERO_PRICE_NOT_ALLOWED"), await Post(new { price = "0", option_values = new { Talla = "M", Color = "Rojo" } }));
        Assert.Equal((HttpStatusCode.Conflict, "SKU_TAKEN"), await Post(new { sku = "taken-1", price = "1", option_values = new { Talla = "M", Color = "Rojo" } }));
        Assert.Equal((HttpStatusCode.Conflict, "BARCODE_TAKEN"), await Post(new { price = "1", barcodes = new[] { new { code = "4006381333931" } }, option_values = new { Talla = "M", Color = "Rojo" } }));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE product_id = @id", ("id", product["id"]!.GetValue<Guid>())));
    }

    [Fact]
    public async Task A_combination_can_exist_only_once_among_non_deleted_variants()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);

        // S / Rojo is the default variant.
        var taken = await admin.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "S", Color = "Rojo" } }, Json);
        Assert.Equal((HttpStatusCode.Conflict, "VARIANT_COMBINATION_TAKEN"), (taken.StatusCode, await CodeOf(taken)));

        await AddVariantAsync(admin, product, "M", "Rojo");
        var again = await admin.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "M", Color = "rojo" } }, Json);
        Assert.Equal("VARIANT_COMBINATION_TAKEN", await CodeOf(again));
    }

    [Fact]
    public async Task Two_simultaneous_creations_of_the_same_combination_produce_one_winner()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var gate = new TaskCompletionSource();

        async Task<HttpStatusCode> Post()
        {
            await gate.Task;
            return (await admin.PostAsJsonAsync(Url(product, "/variants"), new { price = "1000", option_values = new { Talla = "M", Color = "Azul" } }, Json)).StatusCode;
        }

        var tasks = new[] { Post(), Post() }.Select(task => Task.Run(() => task)).ToArray();
        gate.SetResult();
        var codes = await Task.WhenAll(tasks);

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, codes.Order());
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE product_id = @id", ("id", product["id"]!.GetValue<Guid>())));
    }

    [Fact]
    public async Task A_product_without_options_does_not_take_variants()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Simple");

        var response = await admin.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "M" } }, Json);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "PRODUCT_HAS_NO_OPTIONS"), (response.StatusCode, await CodeOf(response)));

        var generate = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "1", cost = "1" }, Json);
        Assert.Equal("PRODUCT_HAS_NO_OPTIONS", await CodeOf(generate));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/v1/products/{Guid.NewGuid()}/variants", new { price = "1" }, Json)).StatusCode);
    }

    [Fact]
    public async Task The_limit_is_100_variants_per_product()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin, options: new { options = new object[] { new { name = "Talla", values = Enumerable.Range(1, 10).Select(number => new { value = $"T{number}" }).ToArray() }, new { name = "Color", values = Enumerable.Range(1, 10).Select(number => new { value = $"C{number}" }).ToArray() } } });

        var generate = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "1000", cost = "500" }, Json);
        Assert.True(HttpStatusCode.OK == generate.StatusCode, await generate.Content.ReadAsStringAsync());
        Assert.Equal(100, (await ReadAsync(generate))["variants"]!.AsArray().Count);

        // An eleventh talla is allowed in the definition, but no more variants fit.
        var current = await GetProductAsync(admin, product);
        var talla = current["options"]![0]!;
        var values = talla["values"]!.AsArray().Select(node => (object)new { id = node!["id"], value = node["value"] }).Append(new { value = "T11" }).ToArray();
        var widened = await PutAsync(admin, Url(product, "/options"), new { options = new object[] { new { id = talla["id"], name = "Talla", values }, new { id = current["options"]![1]!["id"], name = "Color", values = current["options"]![1]!["values"] } } }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal(HttpStatusCode.OK, widened.StatusCode);

        var extra = await admin.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "T11", Color = "C1" } }, Json);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "VARIANT_LIMIT_EXCEEDED"), (extra.StatusCode, await CodeOf(extra)));
        var more = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "1000", cost = "500" }, Json);
        Assert.Equal("VARIANT_LIMIT_EXCEEDED", await CodeOf(more));
        Assert.Equal(100, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE product_id = @id", ("id", product["id"]!.GetValue<Guid>())));
    }

    // ----- generate ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Generate_creates_the_missing_combinations_with_their_own_skus()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);

        var response = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "30000", cost = "12000" }, Json);

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var after = await ReadAsync(response);
        var variants = after["variants"]!.AsArray();
        Assert.Equal(4, variants.Count);
        Assert.Equal(4, variants.Select(node => node!["sku"]!.GetValue<string>()).Distinct().Count());
        Assert.Equal(new[] { "M / Azul", "M / Rojo", "S / Azul", "S / Rojo" }, variants.Select(node => node!["name_suffix"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.Equal("S / Rojo", after["variant"]!["name_suffix"]!.GetValue<string>());
        Assert.Equal("25000.0000", VariantOf(after, "S / Rojo")["price"]!.GetValue<string>());
        Assert.Equal("30000.0000", VariantOf(after, "M / Azul")["price"]!.GetValue<string>());
        Assert.Equal("12000.0000", VariantOf(after, "M / Azul")["cost"]!.GetValue<string>());
        Assert.Equal(3, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.created'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.variants.generated'"));

        // Idempotent: nothing is missing now.
        var again = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "1", cost = "1" }, Json);
        Assert.Equal(4, (await ReadAsync(again))["variants"]!.AsArray().Count);
    }

    [Fact]
    public async Task Generate_skips_combinations_that_exist_and_validates_money()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        await AddVariantAsync(admin, product, "M", "Azul", price: "99999.0000");

        var bad = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "-5", cost = "1" }, Json);
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), (bad.StatusCode, await CodeOf(bad)));
        var zero = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "0", cost = "1" }, Json);
        Assert.Equal("ZERO_PRICE_NOT_ALLOWED", await CodeOf(zero));

        var response = await admin.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "30000", cost = "12000" }, Json);

        var after = await ReadAsync(response);
        Assert.Equal(4, after["variants"]!.AsArray().Count);
        Assert.Equal("99999.0000", VariantOf(after, "M / Azul")["price"]!.GetValue<string>());
    }

    // ----- patch, archive, restore, default --------------------------------------------------------------------------------

    [Fact]
    public async Task Patching_a_variant_changes_sku_threshold_barcodes_and_recombines_with_its_own_etag()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var created = await AddVariantAsync(admin, product, "M", "Azul", sku: "CAM-M-AZ");
        var url = $"/api/v1/variants/{created["id"]!.GetValue<Guid>()}";
        var productVersion = ETagOf(await admin.GetAsync(Url(product)));

        var patched = await PatchAsync(admin, url, new { sku = "CAM-M-AZUL", low_stock_threshold = 4, barcodes = new[] { new { code = "4006381333931" } }, option_values = new { Talla = "M", Color = "Rojo" } }, "\"1\"");

        Assert.True(HttpStatusCode.OK == patched.StatusCode, await patched.Content.ReadAsStringAsync());
        Assert.Equal("\"2\"", ETagOf(patched));
        var body = await ReadAsync(patched);
        Assert.Equal("CAM-M-AZUL", body["sku"]!.GetValue<string>());
        Assert.Equal("4.000", body["low_stock_threshold"]!.GetValue<string>());
        Assert.Equal("M / Rojo", body["name_suffix"]!.GetValue<string>());
        Assert.Equal("4006381333931", body["barcodes"]![0]!["code"]!.GetValue<string>());
        Assert.NotEqual(productVersion, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.updated'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.variant.updated'"));

        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PatchAsync(admin, url, new { sku = "ZZ-1" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await admin.SendAsync(new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(new { sku = "ZZ-1" }, options: Json) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PatchAsync(admin, $"/api/v1/variants/{Guid.NewGuid()}", new { sku = "ZZ-1" }, "\"1\"")).StatusCode);
    }

    [Fact]
    public async Task Patching_a_variant_rejects_taken_values_and_fields_that_are_not_patchable()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin, sku: "CAM-0001");
        var created = await AddVariantAsync(admin, product, "M", "Azul");
        await CreateProductAsync(admin, "Otro", sku: "TAKEN-2");
        var url = $"/api/v1/variants/{created["id"]!.GetValue<Guid>()}";

        var combination = await PatchAsync(admin, url, new { option_values = new { Talla = "S", Color = "Rojo" } }, "\"1\"");
        Assert.Equal((HttpStatusCode.Conflict, "VARIANT_COMBINATION_TAKEN"), (combination.StatusCode, await CodeOf(combination)));
        Assert.Equal("SKU_TAKEN", await CodeOf(await PatchAsync(admin, url, new { sku = "taken-2" }, "\"1\"")));
        Assert.Equal("VALIDATION_FAILED", await CodeOf(await PatchAsync(admin, url, new { option_values = new { Talla = "XXL", Color = "Rojo" } }, "\"1\"")));
        Assert.Equal("VALIDATION_FAILED", await CodeOf(await PatchAsync(admin, url, new { price = "5" }, "\"1\"")));
        Assert.Equal("VALIDATION_FAILED", await CodeOf(await PatchAsync(admin, url, new { name_suffix = "XL" }, "\"1\"")));

        // The suffix of a product with options cannot be edited through the product PATCH either.
        var viaProduct = await PatchAsync(admin, Url(product), new { variant = new { name_suffix = "XL" } }, ETagOf(await admin.GetAsync(Url(product))));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), (viaProduct.StatusCode, await CodeOf(viaProduct)));

        // A PATCH that changes nothing returns the variant as it is.
        var same = await PatchAsync(admin, url, new { sku = "CAM-0002" }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
    }

    [Fact]
    public async Task Archiving_and_restoring_a_variant_follow_the_default_and_last_active_rules()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var defaultVariant = product["variant"]!;
        var other = await AddVariantAsync(admin, product, "M", "Azul");
        var defaultUrl = $"/api/v1/variants/{defaultVariant["id"]!.GetValue<Guid>()}";
        var otherUrl = $"/api/v1/variants/{other["id"]!.GetValue<Guid>()}";

        var isDefault = await admin.PostAsync($"{defaultUrl}/archive", null);
        Assert.Equal((HttpStatusCode.Conflict, "VARIANT_IS_DEFAULT"), (isDefault.StatusCode, await CodeOf(isDefault)));

        var archived = await admin.PostAsync($"{otherUrl}/archive", null);
        Assert.True(HttpStatusCode.OK == archived.StatusCode, await archived.Content.ReadAsStringAsync());
        Assert.Equal("ARCHIVED", (await ReadAsync(archived))["status"]!.GetValue<string>());
        Assert.Equal("ARCHIVED", (await ReadAsync(await admin.PostAsync($"{otherUrl}/archive", null)))["status"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.archived'"));

        var restored = await admin.PostAsync($"{otherUrl}/restore", null);
        Assert.Equal("ACTIVE", (await ReadAsync(restored))["status"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.restored'"));

        // Make the second variant the default and archive the old one: the new default cannot be archived in turn.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{otherUrl}/make-default", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{defaultUrl}/archive", null)).StatusCode);
        var last = await admin.PostAsync($"{otherUrl}/archive", null);
        Assert.Equal("VARIANT_IS_DEFAULT", await CodeOf(last));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/variants/{Guid.NewGuid()}/archive", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/variants/{Guid.NewGuid()}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/variants/{Guid.NewGuid()}/make-default", null)).StatusCode);
    }

    [Fact]
    public async Task The_last_active_variant_cannot_be_archived_when_the_default_is_archived_with_the_product()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var other = await AddVariantAsync(admin, product, "M", "Azul");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(Url(product, "/archive"), null)).StatusCode);

        // Archiving the product archives its default variant; the only active one left cannot be archived on its own.
        var response = await admin.PostAsync($"/api/v1/variants/{other["id"]!.GetValue<Guid>()}/archive", null);

        Assert.Equal((HttpStatusCode.Conflict, "LAST_ACTIVE_VARIANT"), (response.StatusCode, await CodeOf(response)));
    }

    [Fact]
    public async Task Making_a_variant_the_default_moves_the_flag_and_requires_an_active_variant()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var other = await AddVariantAsync(admin, product, "M", "Azul");
        var otherUrl = $"/api/v1/variants/{other["id"]!.GetValue<Guid>()}";
        await admin.PostAsync($"{otherUrl}/archive", null);

        var inactive = await admin.PostAsync($"{otherUrl}/make-default", null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "VARIANT_INACTIVE"), (inactive.StatusCode, await CodeOf(inactive)));

        await admin.PostAsync($"{otherUrl}/restore", null);
        var made = await admin.PostAsync($"{otherUrl}/make-default", null);
        Assert.True(HttpStatusCode.OK == made.StatusCode, await made.Content.ReadAsStringAsync());
        Assert.True((await ReadAsync(made))["is_default"]!.GetValue<bool>());
        var read = await GetProductAsync(admin, product);
        Assert.Equal(other["id"]!.GetValue<Guid>(), read["variant"]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, read["variants"]!.AsArray().Count(node => node!["is_default"]!.GetValue<bool>()));
        Assert.Equal(other["id"]!.GetValue<Guid>(), read["variants"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE product_id = @id AND is_default", ("id", product["id"]!.GetValue<Guid>())));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'variant.updated'"));
    }

    [Fact]
    public async Task Deleting_a_product_deletes_all_its_variants_and_frees_their_skus()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        await AddVariantAsync(admin, product, "M", "Azul", sku: "CAM-M-AZ");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(Url(product))).StatusCode);

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE product_id = @id AND deleted_at IS NULL", ("id", product["id"]!.GetValue<Guid>())));
        await CreateProductAsync(admin, "Nueva", sku: "CAM-M-AZ");
    }

    // ----- POS ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_pos_shows_the_option_values_of_each_variant_and_hides_archived_ones()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin, name: "Camiseta Polo");
        var other = await AddVariantAsync(admin, product, "M", "Azul", sku: "POLO-M-AZ");
        var cashier = (await CreateCashierClientAsync()).Client;

        var search = await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=polo"));
        var rows = search["data"]!.AsArray();
        Assert.Equal(2, rows.Count);
        var found = rows.Single(node => node!["sku"]!.GetValue<string>() == "POLO-M-AZ")!;
        Assert.Equal("Camiseta Polo M / Azul", found["display_name"]!.GetValue<string>());
        Assert.Equal(new Dictionary<string, string> { ["Talla"] = "M", ["Color"] = "Azul" }, Values(found));
        Assert.Equal(["Talla", "Color"], found["option_values"]!.AsArray().Select(node => node!["option"]!.GetValue<string>()));

        var lookup = await ReadAsync(await cashier.GetAsync("/api/v1/pos/lookup?code=polo-m-az"));
        Assert.Equal(new Dictionary<string, string> { ["Talla"] = "M", ["Color"] = "Azul" }, Values(lookup["variant"]!));

        var snapshot = await ReadAsync(await cashier.GetAsync("/api/v1/pos/catalog-snapshot"));
        Assert.Equal(2, snapshot["changed"]!.AsArray().Count(node => node!["option_values"]!.AsArray().Count == 2));

        await admin.PostAsync($"/api/v1/variants/{other["id"]!.GetValue<Guid>()}/archive", null);

        var after = await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=polo"));
        Assert.Equal(["Camiseta Polo S / Rojo"], after["data"]!.AsArray().Select(node => node!["display_name"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.GetAsync("/api/v1/pos/lookup?code=polo-m-az")).StatusCode);
        var removed = await ReadAsync(await cashier.GetAsync("/api/v1/pos/catalog-snapshot"));
        Assert.Contains(other["id"]!.GetValue<Guid>(), removed["deleted"]!.AsArray().Select(node => node!.GetValue<Guid>()));
    }

    [Fact]
    public async Task A_product_without_options_shows_an_empty_option_values_list_in_the_pos()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Agua", sku: "AGUA-1");
        var cashier = (await CreateCashierClientAsync()).Client;

        var search = await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=agua"));

        Assert.Empty(search["data"]![0]!["option_values"]!.AsArray());
    }

    [Fact]
    public async Task An_archived_variant_cannot_be_sold()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var other = await AddVariantAsync(admin, product, "M", "Azul");
        await admin.PostAsync($"/api/v1/variants/{other["id"]!.GetValue<Guid>()}/archive", null);
        var sale = await NewSaleAsync(till.Client);

        var response = await TryAddLineAsync(till.Client, sale, new { variant_id = other["id"]!.GetValue<Guid>() });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "VARIANT_INACTIVE"), await FailureAsync(response));
        var active = await TryAddLineAsync(till.Client, sale, new { variant_id = product["variant"]!["id"]!.GetValue<Guid>() });
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
    }

    // ----- CSV --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_export_writes_one_row_per_variant_with_the_options_column()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin, sku: "CAM-0001");
        await AddVariantAsync(admin, product, "M", "Azul", sku: "CAM-0002");
        await CreateProductAsync(admin, "Agua", sku: "AGUA-1");
        var archived = await AddVariantAsync(admin, product, "M", "Rojo", sku: "CAM-0003");
        await admin.PostAsync($"/api/v1/variants/{archived["id"]!.GetValue<Guid>()}/archive", null);

        var text = await admin.GetStringAsync("/api/v1/exports/products.csv");

        var lines = text.TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.EndsWith(",status,options", lines[0]);
        Assert.Equal(5, lines.Length);
        Assert.Contains(lines, line => line.StartsWith("CAM-0001,Camiseta,", StringComparison.Ordinal) && line.EndsWith(",Talla=S;Color=Rojo", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("CAM-0002,Camiseta,", StringComparison.Ordinal) && line.EndsWith(",Talla=M;Color=Azul", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("CAM-0003,Camiseta,", StringComparison.Ordinal) && line.EndsWith(",Talla=M;Color=Rojo", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("AGUA-1,Agua,", StringComparison.Ordinal) && line.EndsWith(",ACTIVE,", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_import_rejects_rows_with_options_and_accepts_rows_with_an_empty_options_column()
    {
        var admin = await CreateAdminClientAsync();
        var csv = CsvHeader.TrimEnd() + ",options\n"
            + "NEW-1,Camiseta,,,100,50,,true,UNIT,unit,,ACTIVE,Talla=M;Color=Rojo\n"
            + "NEW-2,Gorra,,,100,50,,true,UNIT,unit,,ACTIVE,\n";
        var job = await UploadCsvAsync(admin, csv, skipInvalid: true);
        var id = job["id"]!.GetValue<Guid>();
        Assert.Equal(1, await RunImportJobsAsync());

        var validated = await GetJobAsync(admin, id);
        Assert.Equal(1, validated["error_rows"]!.GetValue<int>());
        var report = await admin.GetStringAsync($"/api/v1/imports/{id}/errors.csv");
        Assert.Contains("2,options,OPTIONS_NOT_SUPPORTED,", report);
        Assert.DoesNotContain("UNKNOWN_COLUMN_IGNORED", report);

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync($"/api/v1/imports/{id}/apply", null)).StatusCode);
        Assert.Equal(1, await RunImportJobsAsync());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE sku = 'NEW-1'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants WHERE sku = 'NEW-2'"));
    }

    // ----- permissions, docs ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_endpoints_need_the_product_permissions()
    {
        var admin = await CreateAdminClientAsync();
        var product = await ProductWithOptionsAsync(admin);
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();
        var reader = CreateAuthenticatedClient("catalog.read");
        var updater = CreateAuthenticatedClient("catalog.products.update");
        var creator = CreateAuthenticatedClient("catalog.products.create");

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Url(product))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(reader, Url(product, "/options"), TallaColor(), "\"2\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync($"/api/v1/variants/{variantId}/archive", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Url(product, "/variants"), new { price = "1" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await updater.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "M", Color = "Azul" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await updater.PostAsJsonAsync(Url(product, "/variants/generate"), new { price = "1", cost = "1" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PostAsync($"/api/v1/variants/{variantId}/make-default", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await creator.PostAsJsonAsync(Url(product, "/variants"), new { price = "1", option_values = new { Talla = "M", Color = "Azul" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await updater.PostAsync($"/api/v1/variants/{variantId}/restore", null)).StatusCode);
    }

    [Fact]
    public async Task The_new_endpoints_are_documented_in_the_openapi_document()
    {
        var document = JsonNode.Parse(await Client.GetStringAsync("/api/v1/openapi.json"))!;
        var paths = document["paths"]!;

        foreach (var (path, method) in new[]
        {
            ("/api/v1/products/{id}/options", "put"),
            ("/api/v1/products/{id}/variants", "post"),
            ("/api/v1/products/{id}/variants/generate", "post"),
            ("/api/v1/variants/{id}", "patch"),
            ("/api/v1/variants/{id}/archive", "post"),
            ("/api/v1/variants/{id}/restore", "post"),
            ("/api/v1/variants/{id}/make-default", "post"),
        })
        {
            var summary = paths[path]?[method]?["summary"]?.GetValue<string>();
            Assert.False(string.IsNullOrWhiteSpace(summary), $"{method} {path} has no summary");
        }
    }
}
