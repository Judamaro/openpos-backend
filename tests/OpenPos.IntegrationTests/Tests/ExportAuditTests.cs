// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>SEG-01 RN-1: exports of data are audited (the product CSV and the personal data of a customer).</summary>
[Collection(ApiCollection.Name)]
public sealed class ExportAuditTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    [Fact]
    public async Task ExportProductsCsv_RecordsAnAuditEntryWithTheFilters()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Agua");

        var response = await admin.GetAsync("/api/v1/exports/products.csv?filter[status]=active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Agua", await response.Content.ReadAsStringAsync());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.products.exported'"));
        Assert.Equal(setup.AdminUserId, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'catalog.products.exported'"));
        Assert.Contains("active", (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'catalog.products.exported'"))!);
    }

    [Fact]
    public async Task ExportCustomer_RecordsAnAuditEntryForTheCustomer()
    {
        var admin = await CreateAdminClientAsync();
        var created = await ReadAsync(await admin.PostAsJsonAsync("/api/v1/customers", new { type = "PERSON", full_name = "Ana Pérez" }, Json));
        var id = created["id"]!.GetValue<Guid>();

        var response = await admin.GetAsync($"/api/v1/customers/{id}/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.exported' AND entity_id = @id", ("id", id.ToString())));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/customers/{Guid.CreateVersion7()}/export")).StatusCode);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.exported'"));
    }
}
