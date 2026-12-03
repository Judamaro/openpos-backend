// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>INV-05: transfers between branches (dispatch at the origin's average cost, single receipt with shortfalls).</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryTransferTests(OpenPosFixture fixture) : StockDocumentTestBase(fixture)
{
    private static object TLine(Guid variantId, string quantity) => new { variant_id = variantId, quantity };

    private async Task<JsonNode> CreateTransferAsync(HttpClient client, Guid from, Guid to, params object[] lines) =>
        await OkBodyAsync(await SendAsync(client, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = from, to_branch_id = to, note = "reposición", lines }), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> ActionAsync(HttpClient client, Guid id, string action, object? body = null, string? ifMatch = null, string? key = null) =>
        SendAsync(client, HttpMethod.Post, $"/api/v1/stock-transfers/{id}/{action}", body, ifMatch, key);

    private static Task<HttpResponseMessage> ReceiveAsync(HttpClient client, Guid id, params (Guid LineId, string Quantity)[] lines) =>
        ActionAsync(client, id, "receive", new { lines = lines.Select(line => new { line_id = line.LineId, quantity_received = line.Quantity }).ToArray() });

    private static Guid LineId(JsonNode transfer, int index = 0) => transfer["lines"]![index]!["id"]!.GetValue<Guid>();

    [Fact]
    public async Task A_transfer_with_a_shortfall_Gherkin_Transferencia_con_faltante()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10", "1000");

        var draft = await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "4"));
        var id = draft["id"]!.GetValue<Guid>();
        Assert.Equal("DRAFT", draft["status"]!.GetValue<string>());
        Assert.Equal("TRF-000001", draft["code"]!.GetValue<string>());
        Assert.Equal(10m, await OnHandAsync(centro, vaso.Id));

        var dispatched = await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));

        Assert.Equal("DISPATCHED", dispatched["status"]!.GetValue<string>());
        Assert.Equal(6m, await OnHandAsync(centro, vaso.Id));
        Assert.Equal("1000.0000", dispatched["lines"]![0]!["unit_cost"]!.GetValue<string>());
        var out1 = (await ReadAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={centro}")))["data"]![0]!;
        Assert.Equal("TRANSFER_OUT", out1["type"]!.GetValue<string>());
        Assert.Equal("-4.000", out1["quantity"]!.GetValue<string>());
        Assert.Equal("STOCK_TRANSFER", out1["source_type"]!.GetValue<string>());
        Assert.Equal(id, out1["source_id"]!.GetValue<Guid>());

        var received = await OkBodyAsync(await ReceiveAsync(admin, id, (LineId(dispatched), "3")));

        Assert.Equal("RECEIVED", received["status"]!.GetValue<string>());
        Assert.True(received["has_discrepancy"]!.GetValue<bool>());
        Assert.Equal("3.000", received["lines"]![0]!["quantity_received"]!.GetValue<string>());
        Assert.Equal("1.000", received["lines"]![0]!["quantity_short"]!.GetValue<string>());
        Assert.Equal(3m, await OnHandAsync(norte, vaso.Id));
        Assert.Equal(1000m, await AvgCostAsync(norte, vaso.Id));
        Assert.Equal(6m, await OnHandAsync(centro, vaso.Id)); // the missing unit does not return to the origin
        var in1 = (await ReadAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={norte}")))["data"]![0]!;
        Assert.Equal("TRANSFER_IN", in1["type"]!.GetValue<string>());
        Assert.Equal("1000.0000", in1["unit_cost"]!.GetValue<string>());

        Assert.Equal(1, await OutboxCountAsync("stock.transfer_dispatched"));
        Assert.Equal(1, await OutboxCountAsync("stock.transfer_received"));
        Assert.Equal(1, await OutboxCountAsync("stock.transfer_discrepancy"));
        var discrepancy = JsonNode.Parse((await LastEventPayloadAsync("stock.transfer_discrepancy"))!)!;
        Assert.Equal("1.000", discrepancy["units_short"]!.GetValue<string>());
        Assert.Equal("VAS-1", discrepancy["lines"]![0]!["sku"]!.GetValue<string>());
        Assert.Equal("1.000", discrepancy["lines"]![0]!["quantity_short"]!.GetValue<string>());
        await AssertLedgerBalancedAsync(centro, vaso.Id);
        await AssertLedgerBalancedAsync(norte, vaso.Id);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.transfer.dispatched' AND entity_id = @id", ("id", id.ToString())));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.transfer.received' AND entity_id = @id", ("id", id.ToString())));
    }

    [Fact]
    public async Task Receiving_recalculates_the_destination_average_with_the_dispatch_cost()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso promedio", "AVG-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10", "1000");
        await ReceiveAsync(admin, norte, vaso.Id, "6", "2000");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "4")))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));

        var received = await OkBodyAsync(await ActionAsync(admin, id, "receive")); // empty body: everything arrived

        Assert.False(received["has_discrepancy"]!.GetValue<bool>());
        Assert.Equal("0.000", received["lines"]![0]!["quantity_short"]!.GetValue<string>());
        Assert.Equal(10m, await OnHandAsync(norte, vaso.Id));
        Assert.Equal(1600m, await AvgCostAsync(norte, vaso.Id)); // (6 x 2000 + 4 x 1000) / 10
        Assert.Equal(1000m, await AvgCostAsync(centro, vaso.Id));
        Assert.Equal(0, await OutboxCountAsync("stock.transfer_discrepancy"));
    }

    [Fact]
    public async Task The_cost_of_a_dispatch_is_the_average_at_that_moment_not_at_creation()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso costo", "CST-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10", "1000");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "2")))["id"]!.GetValue<Guid>();
        await ReceiveAsync(admin, centro, vaso.Id, "10", "3000"); // avg 2000

        var dispatched = await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));
        await OkBodyAsync(await ActionAsync(admin, id, "receive"));

        Assert.Equal("2000.0000", dispatched["lines"]![0]!["unit_cost"]!.GetValue<string>());
        Assert.Equal(2000m, await AvgCostAsync(norte, vaso.Id));
    }

    [Fact]
    public async Task Creating_validates_branches_lines_and_merges_repeated_variants()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso valida", "VAL-1");
        var plato = await CreateVariantAsync(admin, "Plato", "VAL-2");
        var service = await CreateVariantAsync(admin, "Servicio", "VAL-S", trackStock: false);

        var same = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = centro, lines = new[] { TLine(vaso.Id, "1") } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, same.StatusCode);
        Assert.Equal("TRANSFER_SAME_BRANCH", await CodeOf(same));

        var untracked = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = new[] { TLine(service.Id, "1") } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, untracked.StatusCode);
        Assert.Equal("NOT_TRACKED", await CodeOf(untracked));

        foreach (var quantity in new[] { "0", "-2" })
        {
            var invalid = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = new[] { TLine(vaso.Id, quantity) } });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
            Assert.Equal("INVALID_QUANTITY", await CodeOf(invalid));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = Guid.NewGuid(), lines = new[] { TLine(vaso.Id, "1") } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { to_branch_id = norte, lines = new[] { TLine(vaso.Id, "1") } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = Enumerable.Range(0, 501).Select(_ => TLine(vaso.Id, "1")).ToArray() })).StatusCode);

        var merged = await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "2"), TLine(plato.Id, "1"), TLine(vaso.Id, "3"));
        Assert.Equal(2, merged["lines"]!.AsArray().Count);
        Assert.Equal("5.000", merged["lines"]![0]!["quantity_sent"]!.GetValue<string>());

        await DeactivateBranchAsync(admin, norte);
        var inactive = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = new[] { TLine(vaso.Id, "1") } });
        Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode);
        Assert.Equal("BRANCH_INACTIVE", await CodeOf(inactive));
    }

    [Fact]
    public async Task A_dispatch_beyond_stock_lists_the_variants_and_writes_nothing()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var a = await CreateVariantAsync(admin, "Poco A", "INS-A");
        var b = await CreateVariantAsync(admin, "Poco B", "INS-B");
        var c = await CreateVariantAsync(admin, "Suficiente", "INS-C");
        await ReceiveAsync(admin, centro, a.Id, "3");
        await ReceiveAsync(admin, centro, b.Id, "1");
        await ReceiveAsync(admin, centro, c.Id, "10");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(a.Id, "5"), TLine(b.Id, "2"), TLine(c.Id, "1")))["id"]!.GetValue<Guid>();
        var outboxBefore = await OutboxCountAsync("stock.movement_recorded");

        var response = await ActionAsync(admin, id, "dispatch");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var (code, body) = await ProblemAsync(response);
        Assert.Equal("INSUFFICIENT_STOCK", code);
        var variants = body["variants"]!.AsArray();
        Assert.Equal(2, variants.Count);
        Assert.Equal("3.000", variants.Single(node => node!["sku"]!.GetValue<string>() == "INS-A")!["available"]!.GetValue<string>());
        Assert.Equal("DRAFT", (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers/{id}")))["status"]!.GetValue<string>());
        Assert.Equal(10m, await OnHandAsync(centro, c.Id));
        Assert.Equal(0, await MovementCountAsync(c.Id, "TRANSFER_OUT"));
        Assert.Equal(outboxBefore, await OutboxCountAsync("stock.movement_recorded"));
        Assert.Equal(0, await OutboxCountAsync("stock.transfer_dispatched"));
    }

    [Fact]
    public async Task Receiving_more_than_sent_is_rejected_and_leaves_the_transfer_dispatched()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso exceso", "OVR-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "4")))["id"]!.GetValue<Guid>();
        var dispatched = await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));
        var lineId = LineId(dispatched);

        var over = await ReceiveAsync(admin, id, (lineId, "5"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);
        Assert.Equal("TRANSFER_OVER_RECEIPT", await CodeOf(over));
        var negative = await ReceiveAsync(admin, id, (lineId, "-1"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, negative.StatusCode);
        Assert.Equal("INVALID_QUANTITY", await CodeOf(negative));
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveAsync(admin, id, (Guid.NewGuid(), "1"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveAsync(admin, id, (lineId, "1"), (lineId, "1"))).StatusCode);

        Assert.Equal("DISPATCHED", (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers/{id}")))["status"]!.GetValue<string>());
        Assert.Equal(0m, await OnHandAsync(norte, vaso.Id));
        Assert.Equal(0, await MovementCountAsync(vaso.Id, "TRANSFER_IN"));
    }

    [Fact]
    public async Task Receiving_nothing_records_the_whole_quantity_as_short_without_movements()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso perdido", "LST-1");
        await ReceiveAsync(admin, centro, vaso.Id, "5");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "5")))["id"]!.GetValue<Guid>();
        var dispatched = await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));

        var received = await OkBodyAsync(await ReceiveAsync(admin, id, (LineId(dispatched), "0")));

        Assert.True(received["has_discrepancy"]!.GetValue<bool>());
        Assert.Equal("5.000", received["lines"]![0]!["quantity_short"]!.GetValue<string>());
        Assert.Equal(0, await MovementCountAsync(vaso.Id, "TRANSFER_IN"));
        Assert.Equal(1, await OutboxCountAsync("stock.transfer_discrepancy"));
    }

    [Fact]
    public async Task The_state_machine_allows_one_dispatch_one_receipt_and_cancelling_only_drafts()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso estados", "STT-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10");

        var cancelled = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "1")))["id"]!.GetValue<Guid>();
        Assert.Equal("CANCELLED", (await OkBodyAsync(await ActionAsync(admin, cancelled, "cancel")))["status"]!.GetValue<string>());
        foreach (var action in new[] { "dispatch", "receive", "cancel" })
        {
            var response = await ActionAsync(admin, cancelled, action);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("TRANSFER_NOT_EDITABLE", await CodeOf(response));
        }

        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "2")))["id"]!.GetValue<Guid>();
        Assert.Equal("TRANSFER_NOT_EDITABLE", await CodeOf(await ActionAsync(admin, id, "receive"))); // a draft cannot be received
        await OkBodyAsync(await ActionAsync(admin, id, "dispatch"));
        foreach (var action in new[] { "dispatch", "cancel" })
        {
            var response = await ActionAsync(admin, id, action);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("TRANSFER_NOT_EDITABLE", await CodeOf(response));
        }

        await OkBodyAsync(await ActionAsync(admin, id, "receive"));
        var again = await ActionAsync(admin, id, "receive");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("TRANSFER_NOT_EDITABLE", await CodeOf(again));
        Assert.Equal(8m, await OnHandAsync(centro, vaso.Id));
        Assert.Equal(2m, await OnHandAsync(norte, vaso.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await ActionAsync(admin, Guid.NewGuid(), "dispatch")).StatusCode);
    }

    [Fact]
    public async Task Replacing_the_lines_of_a_draft_requires_if_match_and_advances_the_version()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso uno", "REP-1");
        var plato = await CreateVariantAsync(admin, "Plato dos", "REP-2");
        await ReceiveAsync(admin, centro, plato.Id, "10");
        var draft = await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "1"));
        var id = draft["id"]!.GetValue<Guid>();
        var url = $"/api/v1/stock-transfers/{id}/lines";

        var missing = await SendAsync(admin, HttpMethod.Put, url, new { lines = new[] { TLine(plato.Id, "3") } });
        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        var stale = await SendAsync(admin, HttpMethod.Put, url, new { lines = new[] { TLine(plato.Id, "3") } }, "\"9\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var replaced = await SendAsync(admin, HttpMethod.Put, url, new { lines = new[] { TLine(plato.Id, "3") } }, Quoted(draft));
        var body = await OkBodyAsync(replaced);
        Assert.Equal(draft["version"]!.GetValue<int>() + 1, body["version"]!.GetValue<int>());
        Assert.Equal($"\"{body["version"]!.GetValue<int>()}\"", replaced.Headers.ETag!.Tag);
        var line = Assert.Single(body["lines"]!.AsArray())!;
        Assert.Equal("REP-2", line["sku"]!.GetValue<string>());
        Assert.Equal("3.000", line["quantity_sent"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(admin, HttpMethod.Put, url, new { lines = new[] { TLine(plato.Id, "0") } }, Quoted(body))).StatusCode);

        await OkBodyAsync(await ActionAsync(admin, id, "dispatch", ifMatch: Quoted(body)));
        var late = await SendAsync(admin, HttpMethod.Put, url, new { lines = new[] { TLine(plato.Id, "1") } }, "\"3\"");
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("TRANSFER_NOT_EDITABLE", await CodeOf(late));
    }

    [Fact]
    public async Task Dispatch_and_receive_replay_with_the_same_idempotency_key_without_moving_stock_twice()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso replay", "IDM-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "4")))["id"]!.GetValue<Guid>();

        var first = await ActionAsync(admin, id, "dispatch", key: "0198aaaa-0000-7000-8000-000000000002");
        var second = await ActionAsync(admin, id, "dispatch", key: "0198aaaa-0000-7000-8000-000000000002");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal(6m, await OnHandAsync(centro, vaso.Id));

        var received = await ActionAsync(admin, id, "receive", key: "0198aaaa-0000-7000-8000-000000000003");
        var replay = await ActionAsync(admin, id, "receive", key: "0198aaaa-0000-7000-8000-000000000003");
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        Assert.Equal(await received.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        Assert.Equal(4m, await OnHandAsync(norte, vaso.Id));
        Assert.Equal(1, await MovementCountAsync(vaso.Id, "TRANSFER_IN"));
        Assert.Equal(1, await MovementCountAsync(vaso.Id, "TRANSFER_OUT"));
    }

    [Fact]
    public async Task Two_simultaneous_dispatches_move_the_stock_once()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso carrera", "RAC-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "4")))["id"]!.GetValue<Guid>();

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => ActionAsync(admin, id, "dispatch")));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(6m, await OnHandAsync(centro, vaso.Id));
        Assert.Equal(1, await MovementCountAsync(vaso.Id, "TRANSFER_OUT"));

        var receipts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => ActionAsync(admin, id, "receive")));

        Assert.Single(receipts, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(receipts, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(4m, await OnHandAsync(norte, vaso.Id));
        await AssertLedgerBalancedAsync(centro, vaso.Id);
        await AssertLedgerBalancedAsync(norte, vaso.Id);
    }

    [Fact]
    public async Task Dispatch_and_receive_need_their_own_permissions_and_reads_need_inventory_read()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso permisos", "PRM-1");
        await ReceiveAsync(admin, centro, vaso.Id, "10");
        var sender = CreateAuthenticatedClient("inventory.transfer.dispatch", "inventory.read");
        var receiver = CreateAuthenticatedClient("inventory.transfer.receive", "inventory.read");
        var reader = CreateAuthenticatedClient("inventory.read");

        var draft = await CreateTransferAsync(sender, centro, norte, TLine(vaso.Id, "2"));
        var id = draft["id"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(receiver, HttpMethod.Post, "/api/v1/stock-transfers", new { from_branch_id = centro, to_branch_id = norte, lines = new[] { TLine(vaso.Id, "1") } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(receiver, id, "dispatch")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(reader, id, "dispatch")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(receiver, id, "cancel")).StatusCode);

        await OkBodyAsync(await ActionAsync(sender, id, "dispatch"));
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(sender, id, "receive")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(reader, id, "receive")).StatusCode);
        await OkBodyAsync(await ActionAsync(receiver, id, "receive"));
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/v1/stock-transfers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAuthenticatedClient("sales.create").GetAsync($"/api/v1/stock-transfers/{id}")).StatusCode);
    }

    [Fact]
    public async Task Lists_filter_by_branch_direction_and_status_and_page_with_cursor_and_sort()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var sur = await CreateBranchAsync(admin, "SUR");
        var vaso = await CreateVariantAsync(admin, "Vaso lista", "LIS-1");
        await ReceiveAsync(admin, centro, vaso.Id, "20");
        await ReceiveAsync(admin, norte, vaso.Id, "20");

        var first = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "1")))["id"]!.GetValue<Guid>(); // TRF-000001, centro -> norte
        var second = (await CreateTransferAsync(admin, norte, centro, TLine(vaso.Id, "1")))["id"]!.GetValue<Guid>(); // TRF-000002, norte -> centro
        var third = (await CreateTransferAsync(admin, centro, sur, TLine(vaso.Id, "1")))["id"]!.GetValue<Guid>(); // TRF-000003, centro -> sur
        await OkBodyAsync(await ActionAsync(admin, first, "dispatch"));
        await OkBodyAsync(await ActionAsync(admin, third, "cancel"));

        async Task<string[]> CodesAsync(string query) =>
            [.. (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers?{query}")))["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>())];

        Assert.Equal(new[] { "TRF-000003", "TRF-000002", "TRF-000001" }, await CodesAsync($"branch_id={centro}"));
        Assert.Equal(new[] { "TRF-000003", "TRF-000001" }, await CodesAsync($"branch_id={centro}&direction=OUT"));
        Assert.Equal(new[] { "TRF-000002" }, await CodesAsync($"branch_id={centro}&direction=in"));
        Assert.Equal(new[] { "TRF-000001" }, await CodesAsync($"branch_id={norte}&direction=IN"));
        Assert.Equal(new[] { "TRF-000001" }, await CodesAsync($"branch_id={centro}&status=DISPATCHED"));
        Assert.Equal(new[] { "TRF-000003" }, await CodesAsync($"branch_id={sur}"));
        Assert.Equal(new[] { "TRF-000001", "TRF-000002", "TRF-000003" }, await CodesAsync($"branch_id={centro}&sort=number"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/v1/stock-transfers?branch_id={centro}&direction=SIDEWAYS")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/v1/stock-transfers?branch_id={centro}&sort=bogus")).StatusCode);

        var page = await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers?branch_id={centro}&limit=2"));
        Assert.Equal(2, page["data"]!.AsArray().Count);
        var next = await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers?branch_id={centro}&limit=2&cursor={Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>())}"));
        Assert.Equal("TRF-000001", Assert.Single(next["data"]!.AsArray())!["code"]!.GetValue<string>());
        Assert.Null(next["next_cursor"]);
        Assert.Equal(second.ToString(), (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-transfers/{second}")))["id"]!.GetValue<Guid>().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/stock-transfers/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_dispatch_to_a_branch_deactivated_after_creation_is_rejected()
    {
        var (admin, centro) = await AdminAndBranchAsync();
        var norte = await CreateBranchAsync(admin, "NORTE");
        var vaso = await CreateVariantAsync(admin, "Vaso inactiva", "INA-1");
        await ReceiveAsync(admin, centro, vaso.Id, "5");
        var id = (await CreateTransferAsync(admin, centro, norte, TLine(vaso.Id, "1")))["id"]!.GetValue<Guid>();
        await DeactivateBranchAsync(admin, norte);

        var response = await ActionAsync(admin, id, "dispatch");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("BRANCH_INACTIVE", await CodeOf(response));
        Assert.Equal(5m, await OnHandAsync(centro, vaso.Id));
    }
}
