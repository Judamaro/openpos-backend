// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>COM-03: goods receipts, posted in one transaction with the stock, the order and the supplier cost.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchasingReceiptTests(OpenPosFixture fixture) : PurchasingTestBase(fixture)
{
    [Fact]
    public async Task Receiving_an_order_updates_stock_average_cost_order_and_supplier_last_cost_Gherkin_Recepcion_contra_orden()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        await ReceiveAsync(admin, branch, vaso.Id, "10", "1000");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10", "1200"));

        var draft = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order), supplier_invoice_number = "F-77" }), HttpStatusCode.Created);

        Assert.Equal("DRAFT", draft["status"]!.GetValue<string>());
        Assert.Equal("GR-000001", draft["code"]!.GetValue<string>());
        Assert.Equal("10.000", draft["lines"]![0]!["quantity"]!.GetValue<string>()); // prefilled with what is pending
        Assert.Equal(10m, await OnHandAsync(branch, vaso.Id));

        var posted = await OkBodyAsync(await PostReceiptAsync(admin, Id(draft), "6f1b7e0a-0000-4000-8000-000000000001"));

        Assert.Equal("POSTED", posted["status"]!.GetValue<string>());
        Assert.Equal(20m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal(1100m, await AvgCostAsync(branch, vaso.Id));
        Assert.Equal("RECEIVED", (await GetOrderAsync(admin, Id(order)))["status"]!.GetValue<string>());
        var products = await OkBodyAsync(await admin.GetAsync($"/api/v1/suppliers/{Id(supplier)}/products"));
        Assert.Equal("1200.0000", products["data"]![0]!["last_cost"]!.GetValue<string>());
        var movement = (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={branch}")))["data"]![0]!;
        Assert.Equal("PURCHASE_RECEIPT", movement["type"]!.GetValue<string>());
        Assert.Equal("GOODS_RECEIPT", movement["source_type"]!.GetValue<string>());
        Assert.Equal(Id(draft), movement["source_id"]!.GetValue<Guid>());
        Assert.Equal(1, await OutboxCountAsync("purchase_receipt.posted"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'purchasing.receipt.posted' AND entity_id = @id", ("id", Id(draft).ToString())));
        await AssertLedgerBalancedAsync(branch, vaso.Id);

        var replay = await PostReceiptAsync(admin, Id(draft), "6f1b7e0a-0000-4000-8000-000000000001");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(20m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal("RECEIPT_NOT_EDITABLE", (await ProblemAsync(await PostReceiptAsync(admin, Id(draft), "6f1b7e0a-0000-4000-8000-000000000002"))).Code);
    }

    [Fact]
    public async Task A_partial_then_a_full_receipt_moves_the_order_from_PARTIALLY_RECEIVED_to_RECEIVED()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10", "1000"));

        var first = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order), lines = new[] { new { po_line_id = LineOf(order), quantity = "4" } } }), HttpStatusCode.Created);
        await OkBodyAsync(await PostReceiptAsync(admin, Id(first)));

        var partial = await GetOrderAsync(admin, Id(order));
        Assert.Equal("PARTIALLY_RECEIVED", partial["status"]!.GetValue<string>());
        Assert.Equal("6.000", partial["lines"]![0]!["quantity_pending"]!.GetValue<string>());

        var second = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order) }), HttpStatusCode.Created);
        Assert.Equal("6.000", second["lines"]![0]!["quantity"]!.GetValue<string>());
        await OkBodyAsync(await PostReceiptAsync(admin, Id(second)));

        Assert.Equal("RECEIVED", (await GetOrderAsync(admin, Id(order)))["status"]!.GetValue<string>());
        Assert.Equal(10m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal("PO_NOT_RECEIVABLE", (await ProblemAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order) }))).Code);
    }

    [Fact]
    public async Task Receiving_more_than_pending_needs_over_receive_or_an_override_and_is_audited()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10", "1000"));
        var clerk = CreateAuthenticatedClient("purchasing.receipts.create", "purchasing.receipts.post", "purchasing.suppliers.read");
        var draft = await OkBodyAsync(await CreateReceiptAsync(clerk, new { purchase_order_id = Id(order), lines = new[] { new { po_line_id = LineOf(order), quantity = "12" } } }), HttpStatusCode.Created);

        var denied = await PostReceiptAsync(clerk, Id(draft));

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("OVER_RECEIPT_NOT_ALLOWED", (await ProblemAsync(denied)).Code);
        Assert.Equal(0m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal("DRAFT", (await OkBodyAsync(await clerk.GetAsync($"/api/v1/goods-receipts/{Id(draft)}")))["status"]!.GetValue<string>());

        var token = await OverrideTokenAsync(clerk, supervisor, "purchasing.receipts.over_receive");
        var posted = await OkBodyAsync(await PostReceiptAsync(clerk, Id(draft), null, token));

        Assert.Equal("POSTED", posted["status"]!.GetValue<string>());
        Assert.Equal(supervisor.Id, posted["authorized_by"]!.GetValue<Guid>());
        Assert.Equal(12m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal("RECEIVED", (await GetOrderAsync(admin, Id(order)))["status"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'purchasing.receipt.over_received' AND authorized_by = @s", ("s", supervisor.Id)));

        // The holder of the permission posts directly.
        var order2 = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "1", "1000"));
        var big = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order2), lines = new[] { new { po_line_id = LineOf(order2), quantity = "3" } } }), HttpStatusCode.Created);
        Assert.Equal("POSTED", (await OkBodyAsync(await PostReceiptAsync(admin, Id(big))))["status"]!.GetValue<string>());
        await AssertLedgerBalancedAsync(branch, vaso.Id);
    }

    [Fact]
    public async Task Two_concurrent_posts_on_the_same_order_line_cannot_both_pass_the_over_receipt_check()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var order = await ApprovedOrderAsync(admin, Id(supplier), branch, PLine(vaso.Id, "10", "1000"));
        var clerk = CreateAuthenticatedClient("purchasing.receipts.create", "purchasing.receipts.post");
        var a = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order), lines = new[] { new { po_line_id = LineOf(order), quantity = "7" } } }), HttpStatusCode.Created);
        var b = await OkBodyAsync(await CreateReceiptAsync(admin, new { purchase_order_id = Id(order), lines = new[] { new { po_line_id = LineOf(order), quantity = "7" } } }), HttpStatusCode.Created);

        var responses = await Task.WhenAll(PostReceiptAsync(clerk, Id(a)), PostReceiptAsync(clerk, Id(b)));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Forbidden));
        Assert.Equal(7m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal("7.000", (await GetOrderAsync(admin, Id(order)))["lines"]![0]!["quantity_received"]!.GetValue<string>());
        await AssertLedgerBalancedAsync(branch, vaso.Id);
    }

    [Fact]
    public async Task A_direct_receipt_needs_the_direct_permission_and_creates_the_supplier_relation()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1", cost: "700.0000");
        var supplier = await CreateSupplierAsync(admin);
        var body = new { supplier_id = Id(supplier), branch_id = branch, lines = new[] { new { variant_id = vaso.Id, quantity = "5", unit_cost = (string?)null } } };
        var clerk = CreateAuthenticatedClient("purchasing.receipts.create", "purchasing.receipts.post");

        var denied = await CreateReceiptAsync(clerk, body);

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var draft = await OkBodyAsync(await CreateReceiptAsync(admin, body), HttpStatusCode.Created);
        Assert.Equal("700.0000", draft["lines"]![0]!["unit_cost"]!.GetValue<string>());
        Assert.Equal(JsonValueKind.Null, draft["purchase_order_id"] is null ? JsonValueKind.Null : draft["purchase_order_id"]!.GetValueKind());
        var replaced = await OkBodyAsync(await SendAsync(admin, HttpMethod.Put, $"/api/v1/goods-receipts/{Id(draft)}/lines", new { lines = new[] { new { variant_id = vaso.Id, quantity = "6", unit_cost = "750" } } }, Quoted(draft)));
        Assert.Equal("4500.0000", replaced["total"]!.GetValue<string>());

        await OkBodyAsync(await PostReceiptAsync(admin, Id(draft)));

        Assert.Equal(6m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal(750m, await AvgCostAsync(branch, vaso.Id));
        var products = await OkBodyAsync(await admin.GetAsync($"/api/v1/suppliers/{Id(supplier)}/products"));
        Assert.Equal("750.0000", products["data"]![0]!["last_cost"]!.GetValue<string>());
    }

    [Fact]
    public async Task Draft_receipts_can_be_cancelled_but_posted_ones_cannot_and_inactive_suppliers_block_posting()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var line = new[] { new { variant_id = vaso.Id, quantity = "2", unit_cost = (string?)"1000" } };
        var cancelMe = await OkBodyAsync(await CreateReceiptAsync(admin, new { supplier_id = Id(supplier), branch_id = branch, lines = line }), HttpStatusCode.Created);
        var postMe = await OkBodyAsync(await CreateReceiptAsync(admin, new { supplier_id = Id(supplier), branch_id = branch, lines = line }), HttpStatusCode.Created);
        var blocked = await OkBodyAsync(await CreateReceiptAsync(admin, new { supplier_id = Id(supplier), branch_id = branch, lines = line }), HttpStatusCode.Created);

        var cancelled = await OkBodyAsync(await SendAsync(admin, HttpMethod.Post, $"/api/v1/goods-receipts/{Id(cancelMe)}/cancel"));
        Assert.Equal("CANCELLED", cancelled["status"]!.GetValue<string>());
        Assert.Equal("RECEIPT_NOT_EDITABLE", (await ProblemAsync(await PostReceiptAsync(admin, Id(cancelMe)))).Code);
        await OkBodyAsync(await PostReceiptAsync(admin, Id(postMe)));
        Assert.Equal("RECEIPT_NOT_EDITABLE", (await ProblemAsync(await SendAsync(admin, HttpMethod.Post, $"/api/v1/goods-receipts/{Id(postMe)}/cancel"))).Code);

        var fresh = await OkBodyAsync(await admin.GetAsync($"/api/v1/suppliers/{Id(supplier)}"));
        await OkBodyAsync(await SendAsync(admin, HttpMethod.Patch, $"/api/v1/suppliers/{Id(supplier)}", new { status = "INACTIVE" }, Quoted(fresh)));
        Assert.Equal("SUPPLIER_INACTIVE", (await ProblemAsync(await PostReceiptAsync(admin, Id(blocked)))).Code);
        Assert.Equal(2m, await OnHandAsync(branch, vaso.Id));
    }

    [Fact]
    public async Task Receipt_lists_filter_page_and_sort_and_need_permissions()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        var supplier = await CreateSupplierAsync(admin);
        var line = new[] { new { variant_id = vaso.Id, quantity = "2", unit_cost = (string?)"1000" } };
        var one = await OkBodyAsync(await CreateReceiptAsync(admin, new { supplier_id = Id(supplier), branch_id = branch, lines = line }), HttpStatusCode.Created);
        await OkBodyAsync(await CreateReceiptAsync(admin, new { supplier_id = Id(supplier), branch_id = branch, lines = line }), HttpStatusCode.Created);
        await OkBodyAsync(await PostReceiptAsync(admin, Id(one)));

        var all = await OkBodyAsync(await admin.GetAsync("/api/v1/goods-receipts"));
        Assert.Equal("GR-000002", all["data"]![0]!["code"]!.GetValue<string>());
        Assert.Single((await OkBodyAsync(await admin.GetAsync("/api/v1/goods-receipts?status=POSTED")))["data"]!.AsArray());
        Assert.Equal(2, (await OkBodyAsync(await admin.GetAsync($"/api/v1/goods-receipts?supplier_id={Id(supplier)}")))["data"]!.AsArray().Count);
        var page = await OkBodyAsync(await admin.GetAsync("/api/v1/goods-receipts?limit=1&sort=number"));
        Assert.Equal("GR-000001", page["data"]![0]!["code"]!.GetValue<string>());
        Assert.NotNull(page["next_cursor"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAuthenticatedClient("sales.create").GetAsync("/api/v1/goods-receipts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostReceiptAsync(CreateAuthenticatedClient("purchasing.receipts.create"), Id(one))).StatusCode);
    }
}
