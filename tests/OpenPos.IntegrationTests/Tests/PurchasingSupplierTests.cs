// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>COM-01: suppliers and the variants they sell.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchasingSupplierTests(OpenPosFixture fixture) : PurchasingTestBase(fixture)
{
    [Fact]
    public async Task Suppliers_are_created_read_updated_and_listed_with_events()
    {
        var (admin, _) = await AdminAndBranchAsync();

        var created = await CreateSupplierAsync(admin, "Distribuidora Andina", "900.123.456-7", "AND");

        Assert.Equal("ACTIVE", created["status"]!.GetValue<string>());
        Assert.Equal("AND", created["code"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("supplier.created"));
        var id = Id(created);
        var patched = await OkBodyAsync(await SendAsync(admin, HttpMethod.Patch, $"/api/v1/suppliers/{id}", new { email = "ventas@andina.co", payment_terms_days = 30 }, Quoted(created)));
        Assert.Equal("ventas@andina.co", patched["email"]!.GetValue<string>());
        Assert.Equal(30, patched["payment_terms_days"]!.GetValue<int>());
        Assert.Equal(1, await OutboxCountAsync("supplier.updated"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendAsync(admin, HttpMethod.Patch, $"/api/v1/suppliers/{id}", new { notes = "x" }, Quoted(created))).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await SendAsync(admin, HttpMethod.Patch, $"/api/v1/suppliers/{id}", new { notes = "x" })).StatusCode);

        await CreateSupplierAsync(admin, "Zeta");
        var list = await OkBodyAsync(await admin.GetAsync("/api/v1/suppliers?q=andina"));
        Assert.Single(list["data"]!.AsArray());
        var byTax = await OkBodyAsync(await admin.GetAsync("/api/v1/suppliers?q=900123456-7"));
        Assert.Single(byTax["data"]!.AsArray());
        var paged = await OkBodyAsync(await admin.GetAsync("/api/v1/suppliers?limit=1&sort=-name"));
        Assert.Equal("Zeta", paged["data"]![0]!["name"]!.GetValue<string>());
        Assert.NotNull(paged["next_cursor"]);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/suppliers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/suppliers/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_duplicate_tax_id_or_code_is_SUPPLIER_DUPLICATE()
    {
        var (admin, _) = await AdminAndBranchAsync();
        await CreateSupplierAsync(admin, "Uno", "900.111.222", "UNO");

        var sameTax = await SendAsync(admin, HttpMethod.Post, "/api/v1/suppliers", new { name = "Dos", tax_id = "900111222" });
        var sameCode = await SendAsync(admin, HttpMethod.Post, "/api/v1/suppliers", new { name = "Tres", code = "uno" });

        Assert.Equal("SUPPLIER_DUPLICATE", (await ProblemAsync(sameTax)).Code);
        Assert.Equal("SUPPLIER_DUPLICATE", (await ProblemAsync(sameCode)).Code);
        Assert.Equal(HttpStatusCode.Conflict, sameTax.StatusCode);
    }

    [Fact]
    public async Task Delete_is_allowed_without_documents_and_SUPPLIER_IN_USE_otherwise()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var free = await CreateSupplierAsync(admin, "Libre");
        var used = await CreateSupplierAsync(admin, "Usado");
        await CreateOrderAsync(admin, Id(used), branch, PLine(vaso.Id, "1"));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/suppliers/{Id(free)}")).StatusCode);
        var denied = await admin.DeleteAsync($"/api/v1/suppliers/{Id(used)}");

        Assert.Equal("SUPPLIER_IN_USE", (await ProblemAsync(denied)).Code);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/suppliers/{Id(free)}")).StatusCode);
    }

    [Fact]
    public async Task An_inactive_supplier_cannot_receive_new_orders_SUPPLIER_INACTIVE()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var off = await OkBodyAsync(await SendAsync(admin, HttpMethod.Patch, $"/api/v1/suppliers/{Id(supplier)}", new { status = "INACTIVE" }, Quoted(supplier)));
        Assert.Equal("INACTIVE", off["status"]!.GetValue<string>());

        var response = await SendAsync(admin, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = Id(supplier), branch_id = branch, lines = new[] { PLine(vaso.Id, "1") } });

        Assert.Equal("SUPPLIER_INACTIVE", (await ProblemAsync(response)).Code);
    }

    [Fact]
    public async Task Only_one_supplier_is_preferred_per_variant_and_the_last_chosen_wins()
    {
        var (admin, _) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var a = await CreateSupplierAsync(admin, "A");
        var b = await CreateSupplierAsync(admin, "B");

        await OkBodyAsync(await SendAsync(admin, HttpMethod.Put, $"/api/v1/suppliers/{Id(a)}/products", new { items = new[] { new { variant_id = vaso.Id, supplier_sku = "A-1", is_preferred = true } } }));
        var second = await OkBodyAsync(await SendAsync(admin, HttpMethod.Put, $"/api/v1/suppliers/{Id(b)}/products", new { items = new[] { new { variant_id = vaso.Id, is_preferred = true } } }));

        Assert.True(second["data"]![0]!["is_preferred"]!.GetValue<bool>());
        var listA = await OkBodyAsync(await admin.GetAsync($"/api/v1/suppliers/{Id(a)}/products"));
        Assert.False(listA["data"]![0]!["is_preferred"]!.GetValue<bool>());
        Assert.Equal("A-1", listA["data"]![0]!["supplier_sku"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM purchasing.supplier_products WHERE variant_id = @v AND is_preferred", ("v", vaso.Id)));

        var replaced = await OkBodyAsync(await SendAsync(admin, HttpMethod.Put, $"/api/v1/suppliers/{Id(a)}/products", new { items = Array.Empty<object>(), replace = true }));
        Assert.Empty(replaced["data"]!.AsArray());
        Assert.Empty((await OkBodyAsync(await admin.GetAsync($"/api/v1/suppliers/{Id(a)}/products")))["data"]!.AsArray());
    }

    [Fact]
    public async Task Supplier_endpoints_need_their_permissions()
    {
        var (admin, _) = await AdminAndBranchAsync();
        var supplier = await CreateSupplierAsync(admin);
        var reader = CreateAuthenticatedClient("purchasing.suppliers.read");
        var nobody = CreateAuthenticatedClient("sales.create");

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/v1/suppliers/{Id(supplier)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(reader, HttpMethod.Post, "/api/v1/suppliers", new { name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/v1/suppliers")).StatusCode);
    }
}
