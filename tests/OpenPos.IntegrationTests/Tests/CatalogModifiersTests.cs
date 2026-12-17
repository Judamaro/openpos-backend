// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-05: modifier groups and options, their assignment to products, the POS exposure and the sale-side behaviour that does not touch the cart.</summary>
[Collection(ApiCollection.Name)]
public sealed class CatalogModifiersTests(OpenPosFixture fixture) : ModifiersTestBase(fixture)
{
    [Fact]
    public async Task A_group_is_created_with_its_options_and_read_back()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/modifier-groups", GroupBody("Extras", 0, 3, Option("Extra queso", "2000.0000"), Option("Tocineta", "3500.0000")), Json);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.StartsWith("/api/v1/modifier-groups/", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        var group = await ReadAsync(response);
        Assert.Equal("Extras", group["name"]!.GetValue<string>());
        Assert.Equal(0, group["min_select"]!.GetValue<int>());
        Assert.Equal(3, group["max_select"]!.GetValue<int>());
        Assert.Equal("ACTIVE", group["status"]!.GetValue<string>());
        Assert.Equal(["Extra queso", "Tocineta"], group["options"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal("2000.0000", group["options"]![0]!["price_delta"]!.GetValue<string>());
        Assert.Equal([1, 2], group["options"]!.AsArray().Select(node => node!["sort_order"]!.GetValue<int>()));
        Assert.Null(group["options"]![0]!["consumes_variant_id"]);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.modifier_group.created'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'modifier_group.created'"));

        var read = await ReadAsync(await admin.GetAsync($"/api/v1/modifier-groups/{IdOf(group)}"));
        Assert.Equal(IdOf(group), IdOf(read));
        var list = await ReadAsync(await admin.GetAsync("/api/v1/modifier-groups"));
        Assert.Equal([IdOf(group)], list["data"]!.AsArray().Select(node => IdOf(node!)));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/modifier-groups/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_group_is_validated()
    {
        var admin = await CreateAdminClientAsync();

        async Task<HttpResponseMessage> Post(object body) => await admin.PostAsJsonAsync("/api/v1/modifier-groups", body, Json);

        var oneOption = Option("A", "0.0000");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("", 0, 1, oneOption))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody(new string('x', 61), 0, 1, oneOption))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", -1, 1, oneOption))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 0, oneOption))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 3, 2, oneOption, oneOption, oneOption))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1, [.. Enumerable.Range(1, 31).Select(index => Option("O" + index, "0.0000"))]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1, Option("", "0.0000")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1, Option("A", "-1.0000")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1, new { name = "A", price_delta = "1.0000", consumes_quantity = "1.000" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(GroupBody("G", 0, 1, new { name = "A", price_delta = "1.0000", consumes_variant_id = Guid.NewGuid() }))).StatusCode);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.modifier_groups"));
        Assert.Equal(HttpStatusCode.Created, (await Post(GroupBody("G", 1, 1, new { name = "A", price_delta = "0.0000" }))).StatusCode);
    }

    [Fact]
    public async Task Patching_the_options_updates_the_ones_with_id_creates_the_new_and_archives_the_missing()
    {
        var admin = await CreateAdminClientAsync();
        var group = await CreateGroupAsync(admin, "Extras", 0, 3, Option("Queso", "2000.0000"), Option("Tocineta", "3500.0000"), Option("Huevo", "1500.0000"));
        var queso = group["options"]![0]!;
        var tocineta = group["options"]![1]!;
        var huevo = group["options"]![2]!;

        var response = await PatchAsync(
            admin,
            $"/api/v1/modifier-groups/{IdOf(group)}",
            new { name = "Adicionales", options = new object[] { new { id = tocineta["id"], name = "Tocineta crocante", price_delta = "4000.0000" }, new { id = huevo["id"], name = "Huevo", price_delta = "1500.0000" }, new { name = "Aguacate", price_delta = "2500.0000" } } },
            ETagOf(await admin.GetAsync($"/api/v1/modifier-groups/{IdOf(group)}")));

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var patched = await ReadAsync(response);
        Assert.Equal("Adicionales", patched["name"]!.GetValue<string>());
        Assert.Equal(2, patched["version"]!.GetValue<int>());
        var options = patched["options"]!.AsArray();
        Assert.Equal(4, options.Count);
        Assert.Equal("ARCHIVED", options.Single(node => node!["id"]!.GetValue<Guid>() == queso["id"]!.GetValue<Guid>())!["status"]!.GetValue<string>());
        Assert.Equal("Tocineta crocante", options.Single(node => node!["id"]!.GetValue<Guid>() == tocineta["id"]!.GetValue<Guid>())!["name"]!.GetValue<string>());
        Assert.Equal("4000.0000", options.Single(node => node!["id"]!.GetValue<Guid>() == tocineta["id"]!.GetValue<Guid>())!["price_delta"]!.GetValue<string>());
        var created = options.Single(node => node!["name"]!.GetValue<string>() == "Aguacate")!;
        Assert.Equal("ACTIVE", created["status"]!.GetValue<string>());
        Assert.NotEqual(Guid.Empty, created["id"]!.GetValue<Guid>());
        Assert.Equal(3, options.Count(node => node!["status"]!.GetValue<string>() == "ACTIVE"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'modifier_group.updated'"));

        // An option that is not of the group, and a stale version.
        var foreign = await PatchAsync(admin, $"/api/v1/modifier-groups/{IdOf(group)}", new { options = new object[] { new { id = Guid.NewGuid(), name = "X", price_delta = "0.0000" } } }, "\"2\"");
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        var stale = await PatchAsync(admin, $"/api/v1/modifier-groups/{IdOf(group)}", new { name = "Otro" }, "\"1\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeOf(stale)));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await PatchAsync(admin, $"/api/v1/modifier-groups/{IdOf(group)}", new { name = "Otro" }, null!)).StatusCode);
    }

    [Fact]
    public async Task A_group_cannot_require_more_options_than_it_has()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/modifier-groups", GroupBody("Término", 2, 2, Option("Medio", "0.0000")), Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Archiving_a_group_hides_it_from_the_product_and_the_pos_and_restoring_brings_it_back()
    {
        var admin = await CreateAdminClientAsync();
        var group = await CreateGroupAsync(admin, "Extras", 0, 2, Option("Queso", "2000.0000"));
        var burger = await CreateProductAsync(admin, "Hamburguesa", "18000.0000", sku: "HAM-0001", trackStock: false);
        Assert.Equal(HttpStatusCode.OK, (await AssignAsync(admin, burger, group)).StatusCode);
        var cashier = (await CreateCashierClientAsync()).Client;

        var shown = await ReadAsync(await cashier.GetAsync("/api/v1/pos/lookup?code=HAM-0001"));
        Assert.Equal(["Extras"], shown["variant"]!["modifier_groups"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal(["Queso"], shown["variant"]!["modifier_groups"]![0]!["options"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        var searched = await ReadAsync(await cashier.GetAsync("/api/v1/pos/search?q=hamburguesa"));
        Assert.Single(searched["data"]![0]!["modifier_groups"]!.AsArray());
        var snapshot = await ReadAsync(await cashier.GetAsync("/api/v1/pos/catalog-snapshot"));
        Assert.Single(snapshot["changed"]![0]!["modifier_groups"]!.AsArray());
        var cursor = snapshot["next_cursor"]!.GetValue<string>();

        var archived = await ReadAsync(await admin.PostAsync($"/api/v1/modifier-groups/{IdOf(group)}/archive", null));
        Assert.Equal("ARCHIVED", archived["status"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'modifier_group.archived'"));

        // The change reaches the offline snapshot and the group leaves the product and the POS.
        var resent = await ReadAsync(await cashier.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}"));
        Assert.Single(resent["changed"]!.AsArray());
        Assert.Empty(resent["changed"]![0]!["modifier_groups"]!.AsArray());
        Assert.Empty((await ReadAsync(await cashier.GetAsync("/api/v1/pos/lookup?code=HAM-0001")))["variant"]!["modifier_groups"]!.AsArray());
        Assert.Empty((await ReadAsync(await admin.GetAsync($"/api/v1/products/{IdOf(burger)}")))["modifier_groups"]!.AsArray());

        var restored = await ReadAsync(await admin.PostAsync($"/api/v1/modifier-groups/{IdOf(group)}/restore", null));
        Assert.Equal("ACTIVE", restored["status"]!.GetValue<string>());
        Assert.Single((await ReadAsync(await admin.GetAsync($"/api/v1/products/{IdOf(burger)}")))["modifier_groups"]!.AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/modifier-groups/{Guid.NewGuid()}/archive", null)).StatusCode);
        var filtered = await ReadAsync(await admin.GetAsync("/api/v1/modifier-groups?filter[status]=archived"));
        Assert.Empty(filtered["data"]!.AsArray());
    }

    [Fact]
    public async Task Assigning_groups_keeps_the_order_replaces_the_set_and_rejects_archived_unknown_repeated_and_too_many()
    {
        var admin = await CreateAdminClientAsync();
        var burger = await CreateProductAsync(admin, "Hamburguesa", sku: "HAM-0001");
        var first = await CreateGroupAsync(admin, "Término", 1, 1, Option("Medio", "0.0000"), Option("Bien cocido", "0.0000"));
        var second = await CreateGroupAsync(admin, "Extras", 0, 2, Option("Queso", "2000.0000"));
        var archived = await CreateGroupAsync(admin, "Viejo", 0, 1, Option("X", "0.0000"));
        await admin.PostAsync($"/api/v1/modifier-groups/{IdOf(archived)}/archive", null);

        var ok = await AssignAsync(admin, burger, second, first);
        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        var product = await ReadAsync(ok);
        Assert.Equal(["Extras", "Término"], product["modifier_groups"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.product.modifier_groups_set'"));

        var inactive = await AssignAsync(admin, burger, first, archived);
        Assert.Equal((HttpStatusCode.Conflict, "MODIFIER_GROUP_INACTIVE"), (inactive.StatusCode, await CodeOf(inactive)));
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignAsync(admin, burger, first, first)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(admin, $"/api/v1/products/{IdOf(burger)}/modifier-groups", new { group_ids = new[] { Guid.NewGuid() } }, await CurrentETagAsync(admin, burger))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"/api/v1/products/{Guid.NewGuid()}/modifier-groups", new { group_ids = Array.Empty<Guid>() }, "\"1\"")).StatusCode);

        var many = new List<JsonNode>();
        for (var index = 0; index < 11; index++)
        {
            many.Add(await CreateGroupAsync(admin, "G" + index, 0, 1, Option("O", "0.0000")));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await AssignAsync(admin, burger, [.. many])).StatusCode);

        // The set is replaced, not merged.
        var replaced = await ReadAsync(await AssignAsync(admin, burger, first));
        Assert.Equal(["Término"], replaced["modifier_groups"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Empty((await ReadAsync(await AssignAsync(admin, burger)))["modifier_groups"]!.AsArray());
    }

    [Fact]
    public async Task Assigning_groups_requires_the_current_product_version_and_a_real_change_moves_it()
    {
        var admin = await CreateAdminClientAsync();
        var burger = await CreateProductAsync(admin, "Hamburguesa", sku: "HAM-0001");
        var first = await CreateGroupAsync(admin, "Término", 1, 1, Option("Medio", "0.0000"));
        var second = await CreateGroupAsync(admin, "Extras", 0, 2, Option("Queso", "2000.0000"));
        var archived = await CreateGroupAsync(admin, "Viejo", 0, 1, Option("X", "0.0000"));
        await admin.PostAsync($"/api/v1/modifier-groups/{IdOf(archived)}/archive", null);
        var v1 = await CurrentETagAsync(admin, burger);
        var before = (await ReadAsync(await admin.GetAsync($"/api/v1/products/{IdOf(burger)}")))["version"]!.GetValue<int>();

        Assert.Equal(HttpStatusCode.PreconditionRequired, (await AssignAtAsync(admin, burger, null, first)).StatusCode);

        var ok = await AssignAtAsync(admin, burger, v1, first);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var etag = ETagOf(ok);
        var body = await ReadAsync(ok);
        Assert.True(body["version"]!.GetValue<int>() > before);
        Assert.Equal($"\"{body["version"]!.GetValue<int>()}\"", etag);
        Assert.NotEqual(v1, etag);

        async Task AssertStaleAsync(params JsonNode[] groups)
        {
            var stale = await AssignAtAsync(admin, burger, v1, groups);
            Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeOf(stale)));
        }

        await AssertStaleAsync(second);
        await AssertStaleAsync(first);
        await AssertStaleAsync(first, archived);
        var unknown = await PutAsync(admin, $"/api/v1/products/{IdOf(burger)}/modifier-groups", new { group_ids = new[] { Guid.NewGuid() } }, v1);
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (unknown.StatusCode, await CodeOf(unknown)));

        var read = await admin.GetAsync($"/api/v1/products/{IdOf(burger)}");
        Assert.Equal(etag, ETagOf(read));
        Assert.Equal(["Término"], (await ReadAsync(read))["modifier_groups"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
    }

    [Fact]
    public async Task An_option_may_only_consume_a_variant_that_tracks_stock_and_has_no_modifiers()
    {
        var admin = await CreateAdminClientAsync();
        var untracked = await CreateProductAsync(admin, "Salsa", trackStock: false);
        var tracked = await CreateProductAsync(admin, "Queso tajado", trackStock: true);
        var burger = await CreateProductAsync(admin, "Hamburguesa");
        var other = await CreateGroupAsync(admin, "Término", 0, 1, Option("Medio", "0.0000"));
        Assert.Equal(HttpStatusCode.OK, (await AssignAsync(admin, burger, other)).StatusCode);

        async Task<HttpResponseMessage> Create(Guid variant) =>
            await admin.PostAsJsonAsync("/api/v1/modifier-groups", GroupBody("Extras", 0, 1, new { name = "Extra", price_delta = "1000.0000", consumes_variant_id = variant, consumes_quantity = "1.000" }), Json);

        var notTracked = await Create(VariantOf(untracked));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "MODIFIER_CONSUMPTION_INVALID"), (notTracked.StatusCode, await CodeOf(notTracked)));
        var withModifiers = await Create(VariantOf(burger));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "MODIFIER_CONSUMPTION_INVALID"), (withModifiers.StatusCode, await CodeOf(withModifiers)));
        var unknown = await Create(Guid.NewGuid());
        Assert.Equal("MODIFIER_CONSUMPTION_INVALID", await CodeOf(unknown));
        Assert.Equal(HttpStatusCode.Created, (await Create(VariantOf(tracked))).StatusCode);

        // And the other way round: the product of a consumed variant cannot get modifier groups.
        var blocked = await AssignAsync(admin, tracked, other);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "MODIFIER_CONSUMPTION_INVALID"), (blocked.StatusCode, await CodeOf(blocked)));
    }

    [Fact]
    public async Task Changing_a_group_needs_the_update_permission_while_reading_needs_only_the_catalog_one()
    {
        var cashier = (await CreateCashierClientAsync()).Client;

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync("/api/v1/modifier-groups", GroupBody("G", 0, 1, Option("A", "0.0000")), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync("/api/v1/modifier-groups")).StatusCode);
    }
}
