// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.SharedKernel.ValueObjects;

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
        overlap.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(overlap)).ShouldBe("RATE_PERIOD_OVERLAP");

        // A different lineage (other fiscal code) may overlap.
        (await admin.PostAsJsonAsync("/api/v1/tax-rates", new { name = "IVA", type = "PERCENT", rate = "8", fiscal_code = "04" }, Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Updating_a_rate_checks_overlap_and_requires_if_match()
    {
        var admin = await CreateAdminClientAsync();
        var old = await CreateTaxRateAsync(admin, "IVA", 19, to: "2026-12-31");
        var next = await CreateTaxRateAsync(admin, "IVA", 20, from: "2027-01-01");
        var url = $"/api/v1/tax-rates/{next["id"]!.GetValue<Guid>()}";

        (await admin.PatchAsJsonAsync(url, new { valid_from = "2026-12-01" }, Json)).StatusCode.ShouldBe((HttpStatusCode)428);
        var overlap = await PatchAsync(admin, url, new { valid_from = "2026-12-01" }, "\"1\"");
        (await CodeOf(overlap)).ShouldBe("RATE_PERIOD_OVERLAP");

        var ok = await PatchAsync(admin, url, new { rate = "20.5" }, "\"1\"");
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await ReadAsync(ok))["rate"]!.GetValue<string>().ShouldBe("20.500000");
        (await PatchAsync(admin, url, new { rate = "21" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        // Clearing valid_to with an explicit null.
        var cleared = await PatchAsync(admin, $"/api/v1/tax-rates/{old["id"]!.GetValue<Guid>()}", new { valid_to = (string?)null }, "\"1\"");
        (await CodeOf(cleared)).ShouldBe("RATE_PERIOD_OVERLAP");
        (await ReadAsync(await admin.GetAsync(url)))["rate"]!.GetValue<string>().ShouldBe("20.500000");
    }

    [Fact]
    public async Task The_first_profile_is_the_default_and_the_default_cannot_be_unset_deactivated_or_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        var first = await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);
        first["is_default"]!.GetValue<bool>().ShouldBeTrue();
        var firstUrl = $"/api/v1/tax-profiles/{first["id"]!.GetValue<Guid>()}";

        (await CodeOf(await PatchAsync(admin, firstUrl, new { is_default = false }, "\"1\""))).ShouldBe("DEFAULT_PROFILE_REQUIRED");
        (await CodeOf(await PatchAsync(admin, firstUrl, new { status = "INACTIVE" }, "\"1\""))).ShouldBe("DEFAULT_PROFILE_REQUIRED");
        var delete = await admin.DeleteAsync(firstUrl);
        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(delete)).ShouldBe("DEFAULT_PROFILE_REQUIRED");

        // Designating another default moves the flag; there is always exactly one.
        var second = await CreateTaxProfileAsync(admin, "Exento", isDefault: true);
        second["is_default"]!.GetValue<bool>().ShouldBeTrue();
        (await ScalarAsync<long>("SELECT count(*) FROM catalog.tax_profiles WHERE is_default")).ShouldBe(1);
        (await ReadAsync(await admin.GetAsync(firstUrl)))["is_default"]!.GetValue<bool>().ShouldBeFalse();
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
        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(delete)).ShouldBe("TAX_PROFILE_IN_USE");

        var deactivate = await PatchAsync(admin, $"/api/v1/tax-profiles/{id}", new { status = "INACTIVE" }, "\"1\"");
        deactivate.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(deactivate))["status"]!.GetValue<string>().ShouldBe("INACTIVE");

        // An inactive profile cannot be assigned to new products.
        var rejected = await admin.PostAsJsonAsync("/api/v1/products", new { name = "Otro", tax_profile_id = id, variant = new { price = "10" } }, Json);
        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_rate_that_belongs_to_a_profile_is_not_deleted()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19);
        var spare = await CreateTaxRateAsync(admin, "Otra", 1, fiscalCode: null);
        await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);

        var blocked = await admin.DeleteAsync($"/api/v1/tax-rates/{rate["id"]!.GetValue<Guid>()}");
        (await CodeOf(blocked)).ShouldBe("TAX_PROFILE_IN_USE");
        (await admin.DeleteAsync($"/api/v1/tax-rates/{spare["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_co_dian_template_creates_the_colombian_profiles_and_is_idempotent()
    {
        var admin = await CreateAdminClientAsync();

        var first = await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null);
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var body = await ReadAsync(first);
        body["rates_created"]!.GetValue<int>().ShouldBe(4);
        body["profiles_created"]!.GetValue<int>().ShouldBe(5);

        var profiles = (await ReadAsync(await admin.GetAsync("/api/v1/tax-profiles")))["data"]!.AsArray();
        profiles.Select(p => p!["name"]!.GetValue<string>()).Order().ShouldBe(["Excluido", "Exento", "INC 8%", "IVA 19%", "IVA 5%"]);
        profiles.Single(p => p!["name"]!.GetValue<string>() == "Excluido")!["rates"]!.AsArray().ShouldBeEmpty();
        profiles.Single(p => p!["is_default"]!.GetValue<bool>())!["name"]!.GetValue<string>().ShouldBe("IVA 19%");

        var rates = (await ReadAsync(await admin.GetAsync("/api/v1/tax-rates")))["data"]!.AsArray();
        rates.Single(r => r!["name"]!.GetValue<string>() == "INC 8%")!["fiscal_code"]!.GetValue<string>().ShouldBe("04");
        rates.Where(r => r!["name"]!.GetValue<string>().StartsWith("IVA", StringComparison.Ordinal)).ShouldAllBe(r => r!["fiscal_code"]!.GetValue<string>() == "01");

        var again = await ReadAsync(await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null));
        again["rates_created"]!.GetValue<int>().ShouldBe(0);
        again["profiles_created"]!.GetValue<int>().ShouldBe(0);

        var unknown = await admin.PostAsync("/api/v1/tax-profiles/import-template?template=zz", null);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tax_management_needs_the_permission()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        (await cashier.Client.GetAsync("/api/v1/tax-rates")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Rates_and_profiles_publish_events_and_are_audited()
    {
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19);
        await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'tax.rate_updated'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'tax.profile_updated'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action IN ('tax.rate.created', 'tax.profile.created')")).ShouldBe(2);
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

        tax["source"]!.GetValue<string>().ShouldBe("CATEGORY");
        tax["profile_name"]!.GetValue<string>().ShouldBe("IVA 19%");
        tax["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>().ShouldBe("19.000000");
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
        viaParent["source"]!.GetValue<string>().ShouldBe("PARENT_CATEGORY");
        viaParent["profile_id"]!.GetValue<Guid>().ShouldBe(iva5);

        var own = await Effective(await CreateProductAsync(admin, "Sal", categoryId: child["id"]!.GetValue<Guid>(), taxProfileId: exento));
        own["source"]!.GetValue<string>().ShouldBe("PRODUCT");
        own["profile_id"]!.GetValue<Guid>().ShouldBe(exento);

        var fallback = await Effective(await CreateProductAsync(admin, "Cuaderno", categoryId: plain["id"]!.GetValue<Guid>()));
        fallback["source"]!.GetValue<string>().ShouldBe("DEFAULT");
        fallback["profile_id"]!.GetValue<Guid>().ShouldBe(iva19);

        (await admin.GetAsync($"/api/v1/products/{Guid.NewGuid()}/effective-tax")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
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
        after["local_date"]!.GetValue<string>().ShouldBe("2027-01-01");
        after["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>().ShouldBe("20.000000");

        var before = await ReadAsync(await admin.GetAsync($"/api/v1/products/{productId}/effective-tax?at=2027-01-01T04:55:00Z"));
        before["local_date"]!.GetValue<string>().ShouldBe("2026-12-31");
        before["rates"]!.AsArray().Single()!["rate"]!.GetValue<string>().ShouldBe("19.000000");

        // The same through the public contract, inside another module's transaction.
        var resolved = await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            return await sp.GetRequiredService<ITaxResolver>().ResolveAsync(variantId, new DateTimeOffset(2027, 1, 1, 5, 5, 0, TimeSpan.Zero));
        });
        resolved.ShouldNotBeNull();
        resolved.Source.ShouldBe(TaxSource.Product);
        resolved.Rates.Single().Rate.ShouldBe(20m);
        resolved.Rates.Single().Type.ShouldBe(TaxRateType.Percent);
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
        var profile = await CreateTaxProfileAsync(admin, "Mixto", new[] { c, a, b, off }.Select(r => r["id"]!.GetValue<Guid>()));
        var product = await CreateProductAsync(admin, "Plástico", taxProfileId: profile["id"]!.GetValue<Guid>());

        var tax = await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}/effective-tax"));

        tax["rates"]!.AsArray().Select(r => r!["name"]!.GetValue<string>()).ShouldBe(["Bolsa", "Base", "Sobre base"]);
        tax["rates"]![0]!["type"]!.GetValue<string>().ShouldBe("FIXED_PER_UNIT");
        tax["rates"]![2]!["is_compound"]!.GetValue<bool>().ShouldBeTrue();
    }
}
