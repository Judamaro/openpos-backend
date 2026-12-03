// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>COM-02: purchase orders.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchasingOrderTests(OpenPosFixture fixture) : PurchasingTestBase(fixture)
{
    [Fact]
    public async Task An_order_is_created_with_proposed_costs_numbered_edited_and_approved()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1", cost: "800.0000");
        var plato = await CreateVariantAsync(admin, "Plato", "PLA-1", cost: "1500.0000");
        var supplier = await CreateSupplierAsync(admin);

        var order = await CreateOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10"), PLine(plato.Id, "3", "1700"));

        Assert.Equal("DRAFT", order["status"]!.GetValue<string>());
        Assert.Equal("PO-000001", order["code"]!.GetValue<string>());
        Assert.Equal("800.0000", order["lines"]![0]!["unit_cost"]!.GetValue<string>()); // catalog cost
        Assert.Equal("1700.0000", order["lines"]![1]!["unit_cost"]!.GetValue<string>());
        Assert.Equal("13100.0000", order["subtotal"]!.GetValue<string>());
        var id = Id(order);

        var edited = await OkBodyAsync(await SendAsync(admin, HttpMethod.Put, $"/api/v1/purchase-orders/{id}/lines", new { lines = new[] { PLine(vaso.Id, "5", "900") } }, Quoted(order)));
        Assert.Equal("4500.0000", edited["subtotal"]!.GetValue<string>());
        var header = await OkBodyAsync(await SendAsync(admin, HttpMethod.Patch, $"/api/v1/purchase-orders/{id}", new { note = "urgente", expected_at = "2027-01-15" }, Quoted(edited)));
        Assert.Equal("urgente", header["note"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendAsync(admin, HttpMethod.Patch, $"/api/v1/purchase-orders/{id}", new { note = "x" }, Quoted(order))).StatusCode);

        var approved = await OkBodyAsync(await OrderActionAsync(admin, id, "approve"));

        Assert.Equal("APPROVED", approved["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("purchase_order.approved"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'purchasing.order.approved' AND entity_id = @id", ("id", id.ToString())));
        var locked = await SendAsync(admin, HttpMethod.Put, $"/api/v1/purchase-orders/{id}/lines", new { lines = new[] { PLine(vaso.Id, "6") } }, Quoted(approved));
        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(locked)).Code);
        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(await OrderActionAsync(admin, id, "approve"))).Code);
        Assert.Equal("PO-000002", (await CreateOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "1")))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_cost_proposal_prefers_the_last_cost_of_the_supplier()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1", cost: "800.0000");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "5", "950"));
        var receipt = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order) }), HttpStatusCode.Created);
        await OkBodyAsync(await PostReceiptAsync(admin, Id(receipt)));

        var next = await CreateOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "2"));

        Assert.Equal("950.0000", next["lines"]![0]!["unit_cost"]!.GetValue<string>());
    }

    [Fact]
    public async Task Lines_are_validated_and_untracked_variants_are_rejected()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var service = await CreateVariantAsync(admin, "Servicio", "SRV-1", trackStock: false);
        var supplier = await CreateSupplierAsync(admin);

        var untracked = await SendAsync(admin, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = Id(supplier), branch_id = branch, lines = new[] { PLine(service.Id, "1") } });
        var zero = await SendAsync(admin, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = Id(supplier), branch_id = branch, lines = new[] { PLine(vaso.Id, "0") } });
        var empty = await SendAsync(admin, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = Id(supplier), branch_id = branch, lines = Array.Empty<object>() });
        var duplicated = await SendAsync(admin, HttpMethod.Post, "/api/v1/purchase-orders", new { supplier_id = Id(supplier), branch_id = branch, lines = new[] { PLine(vaso.Id, "1"), PLine(vaso.Id, "2") } });

        Assert.Equal("NOT_TRACKED", (await ProblemAsync(untracked)).Code);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, zero.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicated.StatusCode);
    }

    [Fact]
    public async Task Cancel_works_on_draft_and_approved_without_receipts_and_close_needs_an_approved_order()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var draft = await CreateOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "5"));
        var approved = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "5"));

        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(await OrderActionAsync(admin, Id(draft), "close"))).Code);
        Assert.Equal("CANCELLED", (await OkBodyAsync(await OrderActionAsync(admin, Id(draft), "cancel")))["status"]!.GetValue<string>());
        Assert.Equal("CANCELLED", (await OkBodyAsync(await OrderActionAsync(admin, Id(approved), "cancel")))["status"]!.GetValue<string>());
        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(await OrderActionAsync(admin, Id(approved), "cancel"))).Code);
        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(await OrderActionAsync(admin, Id(approved), "close"))).Code);
    }

    [Fact]
    public async Task An_order_with_receipts_cannot_be_cancelled_but_can_be_closed_with_pending_quantities()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10", "1000"));
        var receipt = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order), lines = new[] { new { po_line_id = LineOf(order), quantity = "4" } } }), HttpStatusCode.Created);
        await OkBodyAsync(await PostReceiptAsync(admin, Id(receipt)));

        Assert.Equal("PO_NOT_EDITABLE", (await ProblemAsync(await OrderActionAsync(admin, Id(order), "cancel"))).Code);
        var closed = await OkBodyAsync(await OrderActionAsync(admin, Id(order), "close"));

        Assert.Equal("CLOSED", closed["status"]!.GetValue<string>());
        Assert.Equal("6.000", closed["lines"]![0]!["quantity_pending"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("purchase_order.closed"));
        var again = await CreateReceiptAsync(admin, new { purchase_order_id = Id(order) });
        Assert.Equal("PO_NOT_RECEIVABLE", (await ProblemAsync(again)).Code);
    }

    [Fact]
    public async Task Lists_filter_page_and_sort_and_endpoints_need_their_permissions()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var a = await CreateSupplierAsync(admin, "A");
        var b = await CreateSupplierAsync(admin, "B");
        var first = await CreateOrderAsync(admin, Id(a), branch, PLine(vaso.Id, "1"));
        await CreateOrderAsync(admin, Id(b), branch, PLine(vaso.Id, "2"));
        await OrderActionAsync(admin, Id(first), "approve");

        var all = await OkBodyAsync(await admin.GetAsync("/api/v1/purchase-orders"));
        Assert.Equal("PO-000002", all["data"]![0]!["code"]!.GetValue<string>());
        Assert.Single((await OkBodyAsync(await admin.GetAsync($"/api/v1/purchase-orders?supplier_id={Id(b)}")))["data"]!.AsArray());
        Assert.Single((await OkBodyAsync(await admin.GetAsync("/api/v1/purchase-orders?status=APPROVED")))["data"]!.AsArray());
        var page = await OkBodyAsync(await admin.GetAsync("/api/v1/purchase-orders?limit=1&sort=number"));
        Assert.Equal("PO-000001", page["data"]![0]!["code"]!.GetValue<string>());
        Assert.NotNull(page["next_cursor"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/purchase-orders?sort=bogus")).StatusCode);

        var buyer = CreateAuthenticatedClient("purchasing.orders.manage", "purchasing.suppliers.read");
        var draft = await CreateOrderAsync(buyer, Id(a), branch, PLine(vaso.Id, "1"));
        Assert.Equal(HttpStatusCode.Forbidden, (await OrderActionAsync(buyer, Id(draft), "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAuthenticatedClient("purchasing.suppliers.read").PostAsJsonAsync("/api/v1/purchase-orders", new { supplier_id = Id(a) })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await OrderActionAsync(admin, Id(draft), "approve")).StatusCode);
    }
}
