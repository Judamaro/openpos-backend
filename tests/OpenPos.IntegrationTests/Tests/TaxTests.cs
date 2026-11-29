// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-05: tax rates with validity periods, profiles, the co-dian template and the effective tax resolution.</summary>
public sealed class TaxTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    [Fact]
    public async Task A_legal_change_of_rate_is_two_consecutive_periods_and_overlaps_are_rejected()
    {
        var admin = await CreateAdminClientAsync();
        await CreateTaxRateAsync(admin, "IVA", 19, to: "2026-12-31");
        await CreateTaxRateAsync(admin, "IVA", 20, from: "2027-01-01");

        var overlap = await admin.PostAsJsonAsync("/api/v1/tax-rates", new { name = "iva", type = "PERCENT", rate = "21", fiscal_code = "01", valid_from = "2026-06-01" }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overlap.StatusCode);
        Assert.Equal("RATE_PERIOD_OVERLAP", (await CodeOf(overlap)));

        // A different lineage (other fiscal code) may overlap.
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/tax-rates", new { name = "IVA", type = "PERCENT", rate = "8", fiscal_code = "04" }, Json)).StatusCode);
    }

    [Fact]
    public async Task Updating_a_rate_checks_overlap_and_requires_if_match()
    {
        var admin = await CreateAdminClientAsync();
        var old = await CreateTaxRateAsync(admin, "IVA", 19, to: "2026-12-31");
        var next = await CreateTaxRateAsync(admin, "IVA", 20, from: "2027-01-01");
        var url = $"/api/v1/tax-rates/{next["id"]!.GetValue<Guid>()}";

        Assert.Equal((HttpStatusCode)428, (await admin.PatchAsJsonAsync(url, new { valid_from = "2026-12-01" }, Json)).StatusCode);
        var overlap = await PatchAsync(admin, url, new { valid_from = "2026-12-01" }, "\"1\"");
        Assert.Equal("RATE_PERIOD_OVERLAP", (await CodeOf(overlap)));

        var ok = await PatchAsync(admin, url, new { rate = "20.5" }, "\"1\"");
        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal("20.500000", (await ReadAsync(ok))["rate"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PatchAsync(admin, url, new { rate = "21" }, "\"1\"")).StatusCode);

        // Clearing valid_to with an explicit null.
        var cleared = await PatchAsync(admin, $"/api/v1/tax-rates/{old["id"]!.GetValue<Guid>()}", new { valid_to = (string?)null }, "\"1\"");
        Assert.Equal("RATE_PERIOD_OVERLAP", (await CodeOf(cleared)));
        Assert.Equal("20.500000", (await ReadAsync(await admin.GetAsync(url)))["rate"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_first_profile_is_the_default_and_the_default_cannot_be_unset_deactivated_or_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        var first = await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);
        Assert.True(first["is_default"]!.GetValue<bool>());
        var firstUrl = $"/api/v1/tax-profiles/{first["id"]!.GetValue<Guid>()}";

        Assert.Equal("DEFAULT_PROFILE_REQUIRED", (await CodeOf(await PatchAsync(admin, firstUrl, new { is_default = false }, "\"1\""))));
        Assert.Equal("DEFAULT_PROFILE_REQUIRED", (await CodeOf(await PatchAsync(admin, firstUrl, new { status = "INACTIVE" }, "\"1\""))));
        var delete = await admin.DeleteAsync(firstUrl);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal("DEFAULT_PROFILE_REQUIRED", (await CodeOf(delete)));

        // Designating another default moves the flag; there is always exactly one.
        var second = await CreateTaxProfileAsync(admin, "Exento", isDefault: true);
        Assert.True(second["is_default"]!.GetValue<bool>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.tax_profiles WHERE is_default")));
        Assert.False((await ReadAsync(await admin.GetAsync(firstUrl)))["is_default"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_profile_in_use_cannot_be_deleted_only_deactivated()
    {
        var admin = await CreateAdminClientAsync();
        await CreateTaxProfileAsync(admin, "General");
        var special = await CreateTaxProfileAsync(admin, "Especial");
        var id = special["id"]!.GetValue<Guid>();
        await CreateProductAsync(admin, "Agua", taxProfileId: id);

        var delete = await admin.DeleteAsync($"/api/v1/tax-profiles/{id}");
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal("TAX_PROFILE_IN_USE", (await CodeOf(delete)));

        var deactivate = await PatchAsync(admin, $"/api/v1/tax-profiles/{id}", new { status = "INACTIVE" }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.Equal("INACTIVE", (await ReadAsync(deactivate))["status"]!.GetValue<string>());

        // An inactive profile cannot be assigned to new products.
        var rejected = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Otro", tax_profile_id = id, variant = new { price = "10" } }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    [Fact]
    public async Task A_rate_that_belongs_to_a_profile_is_not_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19);
        var spare = await CreateTaxRateAsync(admin, "Otra", 1, fiscalCode: null);
        await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);

        var blocked = await admin.DeleteAsync($"/api/v1/tax-rates/{rate["id"]!.GetValue<Guid>()}");
        Assert.Equal("TAX_PROFILE_IN_USE", (await CodeOf(blocked)));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/tax-rates/{spare["id"]!.GetValue<Guid>()}")).StatusCode);
    }

    [Fact]
    public async Task The_co_dian_template_creates_the_colombian_profiles_and_is_idempotent()
    {
        var admin = await CreateAdminClientAsync();

        var first = await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null);
        Assert.True(HttpStatusCode.OK == first.StatusCode, await first.Content.ReadAsStringAsync());
        var body = await ReadAsync(first);
        Assert.Equal(4, body["rates_created"]!.GetValue<int>());
        Assert.Equal(5, body["profiles_created"]!.GetValue<int>());

        var profiles = (await ReadAsync(await admin.GetAsync("/api/v1/tax-profiles")))["data"]!.AsArray();
        Assert.Equal(new[] { "Excluido", "Exento", "INC 8%", "IVA 19%", "IVA 5%" }, profiles.Select(node => node!["name"]!.GetValue<string>()).Order());
        Assert.Empty(profiles.Single(node => node!["name"]!.GetValue<string>() == "Excluido")!["rates"]!.AsArray());
        Assert.Equal("IVA 19%", profiles.Single(node => node!["is_default"]!.GetValue<bool>())!["name"]!.GetValue<string>());

        var rates = (await ReadAsync(await admin.GetAsync("/api/v1/tax-rates")))["data"]!.AsArray();
        Assert.Equal("04", rates.Single(node => node!["name"]!.GetValue<string>() == "INC 8%")!["fiscal_code"]!.GetValue<string>());
        Assert.True((rates.Where(node => node!["name"]!.GetValue<string>().StartsWith("IVA", StringComparison.Ordinal))).All(node => node!["fiscal_code"]!.GetValue<string>() == "01"));

        var again = await ReadAsync(await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null));
        Assert.Equal(0, again["rates_created"]!.GetValue<int>());
        Assert.Equal(0, again["profiles_created"]!.GetValue<int>());

        var unknown = await admin.PostAsync("/api/v1/tax-profiles/import-template?template=zz", null);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Tax_management_needs_the_permission()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/tax-rates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null)).StatusCode);
    }

    [Fact]
    public async Task Rates_and_profiles_publish_events_and_are_audited()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19);
        await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'tax.rate_updated'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'tax.profile_updated'")));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action IN ('tax.rate.created', 'tax.profile.created')")));
    }

    // ----- effective tax ------------------------------------------------------------------------------------------------

    private async Task<(HttpClient Admin, Guid Iva19, Guid Iva5, Guid Exento)> SeedProfilesAsync()
    {
        var admin = await CreateAdminClientAsync();
        var r19 = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        var r5 = await CreateTaxRateAsync(admin, "IVA 5%", 5);
        var iva19 = (await CreateTaxProfileAsync(admin, "IVA 19%", [r19["id"]!.GetValue<Guid>()]))["id"]!.GetValue<Guid>();
        var iva5 = (await CreateTaxProfileAsync(admin, "IVA 5%", [r5["id"]!.GetValue<Guid>()]))["id"]!.GetValue<Guid>();
        var exento = (await CreateTaxProfileAsync(admin, "Exento"))["id"]!.GetValue<Guid>();
        return (admin, iva19, iva5, exento);
    }

    [Fact]
    public async Task The_product_inherits_the_profile_of_its_category()
    {
        var (admin, iva19, _, _) = await SeedProfilesAsync();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas", taxProfileId: iva19);
        var agua = await CreateProductAsync(admin, "Agua", categoryId: bebidas["id"]!.GetValue<Guid>());

        var tax = await ReadAsync(await admin.GetAsync($"/api/v1/products/{agua["id"]!.GetValue<Guid>()}/effective-tax"));

        Assert.Equal("CATEGORY", tax["source"]!.GetValue<string>());
        Assert.Equal("IVA 19%", tax["profile_name"]!.GetValue<string>());
        Assert.Equal("19.000000", tax["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>());
    }

    [Fact]
    public async Task Resolution_order_is_product_category_parent_category_default()
    {
        var (admin, iva19, iva5, exento) = await SeedProfilesAsync();
        var root = await CreateCategoryAsync(admin, "Alimentos", taxProfileId: iva5);
        var child = await CreateCategoryAsync(admin, "Granos", parentId: root["id"]!.GetValue<Guid>());
        var plain = await CreateCategoryAsync(admin, "Varios");

        async Task<JsonNode> Effective(JsonNode product) => await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}/effective-tax"));

        var viaParent = await Effective(await CreateProductAsync(admin, "Arroz", categoryId: child["id"]!.GetValue<Guid>()));
        Assert.Equal("PARENT_CATEGORY", viaParent["source"]!.GetValue<string>());
        Assert.Equal(iva5, viaParent["profile_id"]!.GetValue<Guid>());

        var own = await Effective(await CreateProductAsync(admin, "Sal", categoryId: child["id"]!.GetValue<Guid>(), taxProfileId: exento));
        Assert.Equal("PRODUCT", own["source"]!.GetValue<string>());
        Assert.Equal(exento, own["profile_id"]!.GetValue<Guid>());

        var fallback = await Effective(await CreateProductAsync(admin, "Cuaderno", categoryId: plain["id"]!.GetValue<Guid>()));
        Assert.Equal("DEFAULT", fallback["source"]!.GetValue<string>());
        Assert.Equal(iva19, fallback["profile_id"]!.GetValue<Guid>());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/products/{Guid.NewGuid()}/effective-tax")).StatusCode);
    }

    [Fact]
    public async Task Rates_are_evaluated_on_the_local_date_of_the_business_at_midnight()
    {
        var admin = await CreateAdminClientAsync();
        var old = await CreateTaxRateAsync(admin, "IVA", 19, to: "2026-12-31");
        var next = await CreateTaxRateAsync(admin, "IVA", 20, from: "2027-01-01");
        var profile = await CreateTaxProfileAsync(admin, "General", [old["id"]!.GetValue<Guid>(), next["id"]!.GetValue<Guid>()]);
        var product = await CreateProductAsync(admin, "Cuaderno", taxProfileId: profile["id"]!.GetValue<Guid>());
        var productId = product["id"]!.GetValue<Guid>();
        var variantId = product["variant"]!["id"]!.GetValue<Guid>();

        // Bogota is UTC-5: 2027-01-01 00:05 local is 05:05 UTC; 2026-12-31 23:55 local is 04:55 UTC the same day.
        var after = await ReadAsync(await admin.GetAsync($"/api/v1/products/{productId}/effective-tax?at=2027-01-01T05:05:00Z"));
        Assert.Equal("2027-01-01", after["local_date"]!.GetValue<string>());
        Assert.Equal("20.000000", after["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>());

        var before = await ReadAsync(await admin.GetAsync($"/api/v1/products/{productId}/effective-tax?at=2027-01-01T04:55:00Z"));
        Assert.Equal("2026-12-31", before["local_date"]!.GetValue<string>());
        Assert.Equal("19.000000", before["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>());

        // The same through the public contract, inside another module's transaction.
        var resolved = await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            return await sp.GetRequiredService<ITaxResolver>().ResolveAsync(variantId, new DateTimeOffset(2027, 1, 1, 5, 5, 0, TimeSpan.Zero));
        });
        Assert.NotNull(resolved);
        Assert.Equal(TaxSource.Product, resolved.Source);
        Assert.Equal(20m, resolved.Rates.Single().Rate);
        Assert.Equal(TaxRateType.Percent, resolved.Rates.Single().Type);
    }

    [Fact]
    public async Task Compound_and_fixed_rates_keep_the_profile_order_and_inactive_rates_are_skipped()
    {
        var admin = await CreateAdminClientAsync();
        var a = await CreatedAsync(admin, "/api/v1/tax-rates", new { name = "Base", type = "PERCENT", rate = "10", is_compound = false });
        var b = await CreatedAsync(admin, "/api/v1/tax-rates", new { name = "Sobre base", type = "PERCENT", rate = "5", is_compound = true });
        var c = await CreatedAsync(admin, "/api/v1/tax-rates", new { name = "Bolsa", type = "FIXED_PER_UNIT", rate = "50" });
        var off = await CreatedAsync(admin, "/api/v1/tax-rates", new { name = "Apagada", type = "PERCENT", rate = "1" });
        await PatchAsync(admin, $"/api/v1/tax-rates/{off["id"]!.GetValue<Guid>()}", new { status = "INACTIVE" }, "\"1\"");
        var profile = await CreateTaxProfileAsync(admin, "Mixto", new[] { c, a, b, off }.Select(node => node["id"]!.GetValue<Guid>()));
        var product = await CreateProductAsync(admin, "Plástico", taxProfileId: profile["id"]!.GetValue<Guid>());

        var tax = await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}/effective-tax"));

        Assert.Equal(new[] { "Bolsa", "Base", "Sobre base" }, tax["rates"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal("FIXED_PER_UNIT", tax["rates"]![0]!["type"]!.GetValue<string>());
        Assert.True(tax["rates"]![2]!["is_compound"]!.GetValue<bool>());
    }
}
