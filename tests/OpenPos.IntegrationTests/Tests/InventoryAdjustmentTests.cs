// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using OpenPos.IntegrationTests.Infrastructure;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>INV-01: initial stock, adjustments with a reason, posting, reversal, approval threshold and the ledger rules.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryAdjustmentTests(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    [Fact]
    public async Task A_damage_adjustment_lowers_on_hand_and_records_an_ADJUSTMENT_OUT_with_balance_and_user()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var (supervisor, user) = await CreateSupervisorClientAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        (await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nVAS-1,10,500\n")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await AdjustAsync(supervisor, branch, "DAMAGE", [Line(vaso.Id, "-2")]);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["status"]!.GetValue<string>().ShouldBe("POSTED");
        body["code"]!.GetValue<string>().ShouldBe("AJ-000001");
        body["lines"]![0]!["quantity_delta"]!.GetValue<string>().ShouldBe("-2.000");
        body["lines"]![0]!["unit_cost"]!.GetValue<string>().ShouldBe("500.0000"); // the average at which the stock left
        (await OnHandAsync(branch, vaso.Id)).ShouldBe(8m);

        var movements = await ReadAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={branch}"));
        var latest = movements["data"]![0]!;
        latest["type"]!.GetValue<string>().ShouldBe("ADJUSTMENT_OUT");
        latest["quantity"]!.GetValue<string>().ShouldBe("-2.000");
        latest["balance_after"]!.GetValue<string>().ShouldBe("8.000");
        latest["created_by"]!.GetValue<Guid>().ShouldBe(user.Id);
        latest["source_type"]!.GetValue<string>().ShouldBe("ADJUSTMENT");
        latest["reason_code"]!.GetValue<string>().ShouldBe("DAMAGE");
    }

    [Fact]
    public async Task A_draft_writes_no_movements_until_it_is_posted_and_can_be_posted_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Taza");
        await ReceiveAsync(admin, branch, item.Id, "5");

        var draft = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")], post: false));
        draft["status"]!.GetValue<string>().ShouldBe("DRAFT");
        (await OnHandAsync(branch, item.Id)).ShouldBe(5m);
        (await MovementCountAsync(item.Id, "ADJUSTMENT_OUT")).ShouldBe(0);

        var posted = await admin.PostAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/post", null);

        posted.StatusCode.ShouldBe(HttpStatusCode.OK, await posted.Content.ReadAsStringAsync());
        (await ReadAsync(posted))["status"]!.GetValue<string>().ShouldBe("POSTED");
        (await OnHandAsync(branch, item.Id)).ShouldBe(4m);

        var again = await admin.PostAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/post", null);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(again)).ShouldBe("INVALID_STATE");
        (await OnHandAsync(branch, item.Id)).ShouldBe(4m);
    }

    [Fact]
    public async Task A_reason_is_mandatory_and_Otro_needs_a_note_of_ten_characters()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Plato");
        await ReceiveAsync(admin, branch, item.Id, "5");

        var none = await AdjustAsync(admin, branch, null, [Line(item.Id, "-1")]);
        none.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(none)).ShouldBe("REASON_REQUIRED");

        var shortNote = await AdjustAsync(admin, branch, "OTHER", [Line(item.Id, "-1")], note: "poco");
        shortNote.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(shortNote)).ShouldBe("REASON_REQUIRED");

        var unknown = await AdjustAsync(admin, branch, "NOPE", [Line(item.Id, "-1")]);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await AdjustAsync(admin, branch, "OTHER", [Line(item.Id, "-1")], note: "se cayó al piso")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await OnHandAsync(branch, item.Id)).ShouldBe(4m);
    }

    [Fact]
    public async Task The_reason_catalog_is_seeded_and_an_out_reason_rejects_entries()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Cuchara");

        var reasons = (await ReadAsync(await admin.GetAsync("/api/v1/adjustment-reasons")))["data"]!.AsArray();
        reasons.Select(r => r!["code"]!.GetValue<string>()).ShouldBe(["DAMAGE", "EXPIRY", "THEFT", "INTERNAL_USE", "CORRECTION", "OTHER"]);
        reasons.Single(r => r!["code"]!.GetValue<string>() == "OTHER")!["requires_note"]!.GetValue<bool>().ShouldBeTrue();

        var response = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "3", "10")]);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MovementCountAsync(item.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task An_exit_beyond_stock_is_rejected_listing_the_variants_with_what_is_available_and_nothing_is_written()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Variante A", "INS-A");
        var b = await CreateVariantAsync(admin, "Variante B", "INS-B");
        var c = await CreateVariantAsync(admin, "Variante C", "INS-C");
        await ReceiveAsync(admin, branch, a.Id, "3");
        await ReceiveAsync(admin, branch, b.Id, "1");
        await ReceiveAsync(admin, branch, c.Id, "10");
        var outboxBefore = await OutboxCountAsync("stock.movement_recorded");

        var response = await AdjustAsync(admin, branch, "DAMAGE", [Line(a.Id, "-5"), Line(b.Id, "-2"), Line(c.Id, "-1")]);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var (code, body) = await ProblemAsync(response);
        code.ShouldBe("INSUFFICIENT_STOCK");
        var variants = body["variants"]!.AsArray();
        variants.Count.ShouldBe(2);
        variants.Single(v => v!["sku"]!.GetValue<string>() == "INS-A")!["available"]!.GetValue<string>().ShouldBe("3.000");
        variants.Single(v => v!["sku"]!.GetValue<string>() == "INS-A")!["requested"]!.GetValue<string>().ShouldBe("5.000");
        variants.Single(v => v!["sku"]!.GetValue<string>() == "INS-B")!["available"]!.GetValue<string>().ShouldBe("1.000");
        body["detail"]!.GetValue<string>().ShouldContain("INS-A");
        (await OnHandAsync(branch, c.Id)).ShouldBe(10m);
        (await OnHandAsync(branch, a.Id)).ShouldBe(3m);
        (await OutboxCountAsync("stock.movement_recorded")).ShouldBe(outboxBefore);
        (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments WHERE reason_code = 'DAMAGE'")).ShouldBe(0);
    }

    [Fact]
    public async Task A_variant_that_allows_negative_stock_can_go_below_zero()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Insumo", allowNegative: true);

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "-3")]);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await OnHandAsync(branch, item.Id)).ShouldBe(-3m);
    }

    [Fact]
    public async Task A_variant_that_does_not_track_stock_cannot_be_adjusted()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var service = await CreateVariantAsync(admin, "Servicio", trackStock: false);

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(service.Id, "1", "10")]);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(response)).ShouldBe("NOT_TRACKED");
        (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments")).ShouldBe(0);
    }

    [Fact]
    public async Task An_unknown_variant_is_not_found()
    {
        var (admin, branch) = await AdminAndBranchAsync();

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(Guid.NewGuid(), "1", "10")]);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Entries_recompute_the_weighted_average_cost_and_exits_use_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Café", "CAF-1");

        await ReceiveAsync(admin, branch, item.Id, "10", "100");
        await ReceiveAsync(admin, branch, item.Id, "10", "200");
        (await AvgCostAsync(branch, item.Id)).ShouldBe(150m);
        var exit = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")]));
        exit["lines"]![0]!["unit_cost"]!.GetValue<string>().ShouldBe("150.0000");

        var stock = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=caf"));
        var row = stock["data"]!.AsArray().Single()!;
        row["sku"]!.GetValue<string>().ShouldBe("CAF-1");
        row["avg_cost"]!.GetValue<string>().ShouldBe("150.0000");
        row["on_hand"]!.GetValue<string>().ShouldBe("16.000");
        row["available"]!.GetValue<string>().ShouldBe("16.000");
    }

    [Fact]
    public async Task An_entry_without_a_cost_keeps_the_average_and_falls_back_to_the_catalog_cost_for_the_first_one()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Azúcar", cost: "800.0000");

        await ReceiveAsync(admin, branch, item.Id, "10", unitCost: null);
        (await AvgCostAsync(branch, item.Id)).ShouldBe(800m);
        await ReceiveAsync(admin, branch, item.Id, "5", unitCost: null);
        (await AvgCostAsync(branch, item.Id)).ShouldBe(800m);
    }

    [Fact]
    public async Task A_posted_adjustment_can_be_reversed_by_an_inverse_adjustment_that_references_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Jarra");
        await ReceiveAsync(admin, branch, item.Id, "10", "300");
        var original = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")]));
        var originalId = original["id"]!.GetValue<Guid>();
        (await OnHandAsync(branch, item.Id)).ShouldBe(6m);

        var response = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{originalId}/reverse", new { note = "conteo equivocado" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var reversal = await ReadAsync(response);
        reversal["reverses_id"]!.GetValue<Guid>().ShouldBe(originalId);
        reversal["status"]!.GetValue<string>().ShouldBe("POSTED");
        reversal["lines"]![0]!["quantity_delta"]!.GetValue<string>().ShouldBe("4.000");
        (await OnHandAsync(branch, item.Id)).ShouldBe(10m);
        (await AvgCostAsync(branch, item.Id)).ShouldBe(300m);
        (await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments/{originalId}")))["status"]!.GetValue<string>().ShouldBe("REVERSED");

        var second = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{originalId}/reverse", new { });
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(second)).ShouldBe("INVALID_STATE");

        var reverseTheReversal = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{reversal["id"]!.GetValue<Guid>()}/reverse", new { });
        reverseTheReversal.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await OnHandAsync(branch, item.Id)).ShouldBe(10m);
    }

    [Fact]
    public async Task A_draft_cannot_be_reversed_and_reversing_an_entry_that_was_consumed_is_insufficient_stock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Bandeja");
        var draft = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "5", "10")], post: false));
        (await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/reverse", new { })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var entry = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "5", "10")]));
        (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")])).StatusCode.ShouldBe(HttpStatusCode.Created);

        var response = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{entry["id"]!.GetValue<Guid>()}/reverse", new { });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("INSUFFICIENT_STOCK");
        (await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments/{entry["id"]!.GetValue<Guid>()}")))["status"]!.GetValue<string>().ShouldBe("POSTED");
        (await OnHandAsync(branch, item.Id)).ShouldBe(1m);
    }

    [Fact]
    public async Task Adjustments_get_consecutive_numbers_per_branch_and_list_newest_first()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Servilleta");
        for (var i = 0; i < 3; i++)
        {
            await ReceiveAsync(admin, branch, item.Id, "1");
        }

        var page = await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments?branch_id={branch}&limit=2"));

        page["data"]!.AsArray().Select(a => a!["code"]!.GetValue<string>()).ShouldBe(["AJ-000003", "AJ-000002"]);
        var next = await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments?branch_id={branch}&limit=2&cursor={Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>())}"));
        next["data"]!.AsArray().Select(a => a!["code"]!.GetValue<string>()).ShouldBe(["AJ-000001"]);
        next["next_cursor"].ShouldBeNull();
    }

    // ---- approval above the value threshold ----

    [Fact]
    public async Task An_adjustment_above_the_threshold_needs_the_approve_permission()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Televisor");
        await ReceiveAsync(admin, branch, item.Id, "10", "300000"); // 3,000,000 in stock
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");

        var small = await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-1")]); // 300,000
        small.StatusCode.ShouldBe(HttpStatusCode.Created, await small.Content.ReadAsStringAsync());

        var big = await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-2")]); // 600,000

        big.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var (code, body) = await ProblemAsync(big);
        code.ShouldBe("ADJUSTMENT_APPROVAL_REQUIRED");
        body["threshold"]!.GetValue<string>().ShouldBe("500000.0000");
        body["value"]!.GetValue<string>().ShouldBe("600000.0000");
        (await OnHandAsync(branch, item.Id)).ShouldBe(9m);

        // The approve permission (or an administrator) posts it directly.
        (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-2")])).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await OnHandAsync(branch, item.Id)).ShouldBe(7m);
    }

    [Fact]
    public async Task A_supervisor_override_approves_a_large_adjustment_once_and_the_audit_names_both()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var item = await CreateVariantAsync(admin, "Nevera");
        await ReceiveAsync(admin, branch, item.Id, "5", "400000");
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");

        var tokenResponse = await clerk.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission = "inventory.adjust.approve" }, Json);
        tokenResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await tokenResponse.Content.ReadAsStringAsync());
        var token = (await ReadAsync(tokenResponse))["override_token"]!.GetValue<string>();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/stock-adjustments")
        {
            Content = JsonContent.Create(new { branch_id = branch, reason_code = "THEFT", post = true, lines = new[] { Line(item.Id, "-2") } }),
        };
        request.Headers.Add("X-Override-Token", token);
        var response = await clerk.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await OnHandAsync(branch, item.Id)).ShouldBe(3m);
        (await ScalarAsync<long>(
            "SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.posted' AND authorized_by = @sup",
            ("sup", supervisor.Id))).ShouldBe(1);

        // The token is single use.
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/stock-adjustments")
        {
            Content = JsonContent.Create(new { branch_id = branch, reason_code = "THEFT", post = true, lines = new[] { Line(item.Id, "-2") } }),
        };
        replay.Headers.Add("X-Override-Token", token);
        var again = await clerk.SendAsync(replay);
        again.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await OnHandAsync(branch, item.Id)).ShouldBe(3m);
    }

    [Fact]
    public async Task The_approval_threshold_is_configurable_and_defaults_to_500000()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Mesa");
        await ReceiveAsync(admin, branch, item.Id, "10", "100000");
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");

        (await ReadAsync(await clerk.GetAsync("/api/v1/settings/inventory")))["adjustment_approval_threshold"]!.GetValue<string>().ShouldBe("500000.0000");
        var forbidden = await clerk.PutAsJsonAsync("/api/v1/settings/inventory", new { adjustment_approval_threshold = "100000.0000" }, Json);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-5")])).StatusCode.ShouldBe(HttpStatusCode.Created); // exactly 500,000: not above
        var updated = await admin.PutAsJsonAsync("/api/v1/settings/inventory", new { adjustment_approval_threshold = "100000.0000" }, Json);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());

        var blocked = await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-2")]); // 200,000
        blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(blocked)).ShouldBe("ADJUSTMENT_APPROVAL_REQUIRED");
    }

    // ---- initial stock ----

    [Fact]
    public async Task Initial_stock_creates_INITIAL_movements_with_the_cost_and_is_allowed_only_once_per_variant()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Gaseosa", "INI-A");
        var b = await CreateVariantAsync(admin, "Agua", "INI-B", cost: "700.0000");

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nINI-A,12,1500.5\nini-b,6,\n");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["rows"]!.GetValue<int>().ShouldBe(2);
        body["applied"]!.GetValue<int>().ShouldBe(2);
        (await OnHandAsync(branch, a.Id)).ShouldBe(12m);
        (await AvgCostAsync(branch, a.Id)).ShouldBe(1500.5m);
        (await AvgCostAsync(branch, b.Id)).ShouldBe(700m); // no cost in the file: the catalog cost
        (await MovementCountAsync(a.Id, "INITIAL")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT source_type FROM inventory.stock_movements WHERE variant_id = @v", ("v", a.Id))).ShouldBe("INITIAL_IMPORT");

        var second = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nINI-A,5,1\n");

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var (code, problem) = await ProblemAsync(second);
        code.ShouldBe("INITIAL_STOCK_NOT_ALLOWED");
        problem["errors"]![0]!["field"]!.GetValue<string>().ShouldBe("rows[1].sku");
        (await OnHandAsync(branch, a.Id)).ShouldBe(12m);
    }

    [Fact]
    public async Task Initial_stock_is_not_allowed_after_any_other_movement_and_the_import_is_all_or_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var used = await CreateVariantAsync(admin, "Usado", "ALL-1");
        var fresh = await CreateVariantAsync(admin, "Nuevo", "ALL-2");
        await ReceiveAsync(admin, branch, used.Id, "1");

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nALL-2,10,100\nALL-1,5,100\n");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("INITIAL_STOCK_NOT_ALLOWED");
        (await MovementCountAsync(fresh.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Initial_stock_reports_every_bad_row_and_writes_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var ok = await CreateVariantAsync(admin, "Bueno", "BAD-1");
        await CreateVariantAsync(admin, "Servicio", "BAD-SVC", trackStock: false);

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nBAD-1,5,10\nNOPE,1,1\nBAD-SVC,1,1\nBAD-1,2,2\n");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var (code, body) = await ProblemAsync(response);
        code.ShouldBe("VALIDATION_FAILED");
        var errors = body["errors"]!.AsArray().Select(e => (Field: e!["field"]!.GetValue<string>(), Code: e["code"]!.GetValue<string>())).ToList();
        errors.ShouldContain(("rows[2].sku", "SKU_NOT_FOUND"));
        errors.ShouldContain(("rows[3].sku", "NOT_TRACKED"));
        errors.ShouldContain(("rows[4].sku", "DUPLICATE_SKU"));
        (await MovementCountAsync(ok.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Initial_stock_accepts_semicolons_and_rejects_a_missing_header_or_bad_encoding()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Semi", "SEM-1");

        (await ImportInitialStockAsync(admin, branch, "sku;quantity;unit_cost\nSEM-1;3;10\n")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OnHandAsync(branch, item.Id)).ShouldBe(3m);

        var noHeader = await ImportInitialStockAsync(admin, branch, "foo,bar\n1,2\n");
        noHeader.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(noHeader)).ShouldBe("MISSING_HEADER");

        using var form = new MultipartFormDataContent { { new ByteArrayContent([0xFF, 0xFE, 0x00, 0xC3, 0x28]), "file", "stock.csv" } };
        var encoding = await admin.PostAsync($"/api/v1/imports/initial-stock?branch_id={branch}", form);
        encoding.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(encoding)).ShouldBe("INVALID_ENCODING");
    }

    // ---- events, audit, idempotency, permissions ----

    [Fact]
    public async Task Posting_writes_one_movement_event_per_line_and_one_adjusted_event_in_the_same_transaction()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Ev A");
        var b = await CreateVariantAsync(admin, "Ev B");
        var c = await CreateVariantAsync(admin, "Ev C");
        await ReceiveAsync(admin, branch, a.Id, "5");
        await ReceiveAsync(admin, branch, b.Id, "5");
        await ReceiveAsync(admin, branch, c.Id, "5");
        var movementsBefore = await OutboxCountAsync("stock.movement_recorded");
        var adjustedBefore = await OutboxCountAsync("stock.adjusted");

        (await AdjustAsync(admin, branch, "DAMAGE", [Line(a.Id, "-1"), Line(b.Id, "-1"), Line(c.Id, "-1")])).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await OutboxCountAsync("stock.movement_recorded")).ShouldBe(movementsBefore + 3);
        (await OutboxCountAsync("stock.adjusted")).ShouldBe(adjustedBefore + 1);
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'stock.movement_recorded' ORDER BY occurred_at DESC LIMIT 1");
        JsonNode.Parse(payload!)!["type"]!.GetValue<string>().ShouldBe("ADJUSTMENT_OUT");
    }

    [Fact]
    public async Task The_stock_events_are_dispatched_by_the_outbox_processor()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Despacho", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-3")]);
        await SellAsync(branch, Guid.NewGuid(), true, (item.Id, 9m));
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NULL")).ShouldBeGreaterThan(0);

        (await DispatchOutboxAsync()).ShouldBeGreaterThan(0);

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NULL")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE last_error IS NOT NULL")).ShouldBe(0);
        (await OutboxCountAsync("stock.negative_detected")).ShouldBe(1);
    }

    [Fact]
    public async Task Every_post_and_reversal_is_audited_with_the_actor()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Auditado");
        await ReceiveAsync(admin, branch, item.Id, "5");
        var posted = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")]));
        await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{posted["id"]!.GetValue<Guid>()}/reverse", new { });

        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.posted' AND entity_id = @id", ("id", posted["id"]!.GetValue<string>()))).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.reversed'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action LIKE 'inventory.adjustment.%' AND actor_id IS NULL")).ShouldBe(0);
    }

    [Fact]
    public async Task A_retry_with_the_same_idempotency_key_posts_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Idem");
        await ReceiveAsync(admin, branch, item.Id, "5");
        var key = Guid.NewGuid().ToString();

        var first = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-2")], idempotencyKey: key);
        var second = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-2")], idempotencyKey: key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadAsync(second))["id"]!.GetValue<Guid>().ShouldBe((await ReadAsync(first))["id"]!.GetValue<Guid>());
        (await OnHandAsync(branch, item.Id)).ShouldBe(3m);

        var different = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")], idempotencyKey: key);
        different.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(different)).ShouldBe("IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task A_cashier_reads_stock_but_cannot_adjust_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Leche", "LEC-1");
        await ReceiveAsync(admin, branch, item.Id, "7");
        var cashier = await CreateCashierClientAsync();

        var stock = await cashier.Client.GetAsync("/api/v1/stock"); // branch from the token
        stock.StatusCode.ShouldBe(HttpStatusCode.OK, await stock.Content.ReadAsStringAsync());
        (await ReadAsync(stock))["data"]![0]!["on_hand"]!.GetValue<string>().ShouldBe("7.000");

        (await AdjustAsync(cashier.Client, branch, "DAMAGE", [Line(item.Id, "-1")])).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ImportInitialStockAsync(cashier.Client, branch, "sku,quantity\nLEC-1,1\n")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await OnHandAsync(branch, item.Id)).ShouldBe(7m);
    }

    // ---- reads ----

    [Fact]
    public async Task Movements_are_paged_newest_first_without_gaps_or_repeats()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Paginado");
        for (var i = 1; i <= 5; i++)
        {
            await ReceiveAsync(admin, branch, item.Id, i.ToString());
        }

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var url = $"/api/v1/stock/{item.Id}/movements?branch_id={branch}&limit=2" + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
            var page = await ReadAsync(await admin.GetAsync(url));
            seen.AddRange(page["data"]!.AsArray().Select(m => m!["quantity"]!.GetValue<string>()));
            cursor = page["next_cursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        seen.ShouldBe(["5.000", "4.000", "3.000", "2.000", "1.000"]);
    }

    [Fact]
    public async Task The_stock_list_filters_by_text_and_by_low_stock_using_the_catalog_thresholds()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var low = await CreateVariantAsync(admin, "Arroz bajo", "LST-1", threshold: "5");
        var ok = await CreateVariantAsync(admin, "Arroz bien", "LST-2", threshold: "5");
        var noThreshold = await CreateVariantAsync(admin, "Sal", "LST-3");
        await ReceiveAsync(admin, branch, low.Id, "5");
        await ReceiveAsync(admin, branch, ok.Id, "6");
        await ReceiveAsync(admin, branch, noThreshold.Id, "1");

        var lowOnly = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&filter[low]=true"));
        lowOnly["data"]!.AsArray().Select(r => r!["sku"]!.GetValue<string>()).ShouldBe(["LST-1"]);
        lowOnly["data"]![0]!["is_low"]!.GetValue<bool>().ShouldBeTrue();
        lowOnly["data"]![0]!["threshold"]!.GetValue<string>().ShouldBe("5.000");

        var arroz = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=ARROZ"));
        arroz["data"]!.AsArray().Select(r => r!["sku"]!.GetValue<string>()).Order().ShouldBe(["LST-1", "LST-2"]);
        (await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=lst-3")))["data"]!.AsArray().Count.ShouldBe(1);
        (await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=zzz")))["data"]!.AsArray().Count.ShouldBe(0);

        var paged = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&limit=2"));
        paged["data"]!.AsArray().Count.ShouldBe(2);
        paged["next_cursor"].ShouldNotBeNull();
        var rest = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&limit=2&cursor={Uri.EscapeDataString(paged["next_cursor"]!.GetValue<string>())}"));
        rest["data"]!.AsArray().Count.ShouldBe(1);
    }

    // ---- ledger integrity ----

    [Fact]
    public async Task The_application_role_can_read_and_insert_movements_but_not_update_them()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Libro mayor");
        await ReceiveAsync(admin, branch, item.Id, "3");

        // The migration revokes UPDATE and DELETE on the ledger from the restricted role the application is meant to connect with.
        (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'INSERT')")).ShouldBeTrue();
        (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'UPDATE')")).ShouldBeFalse();
        (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'DELETE')")).ShouldBeFalse();
        (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_levels', 'UPDATE')")).ShouldBeTrue();
    }

    [Fact]
    public async Task On_hand_always_equals_the_sum_of_the_movements_and_each_balance_follows_the_previous_one_for_random_sequences()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Aleatorio", allowNegative: false);
        var random = new Random(20261126);
        var saleNumber = 0;
        var sales = new List<Guid>();

        for (var step = 0; step < 60; step++)
        {
            switch (random.Next(0, 4))
            {
                case 0:
                    await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, random.Next(1, 15).ToString(), random.Next(1, 500).ToString())]);
                    break;
                case 1:
                    await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, (-random.Next(1, 8)).ToString())]); // may be rejected: nothing written
                    break;
                case 2:
                    var saleId = Guid.NewGuid();
                    var sold = await SellAsync(branch, saleId, offline: random.Next(0, 6) == 0, (item.Id, random.Next(1, 6)));
                    if (sold.IsSuccess)
                    {
                        sales.Add(saleId);
                        saleNumber++;
                    }

                    break;
                default:
                    if (sales.Count > 0)
                    {
                        var index = random.Next(0, sales.Count);
                        (await WithLedgerAsync(l => l.ReverseSaleAsync(sales[index]))).IsSuccess.ShouldBeTrue();
                    }

                    break;
            }

            (await OnHandAsync(branch, item.Id)).ShouldBe(await MovementSumAsync(branch, item.Id), $"after step {step}");
        }

        saleNumber.ShouldBeGreaterThan(0);

        // Each balance_after is the previous one plus the quantity, in ledger order.
        var rows = await WithScopeAsync(async sp =>
        {
            await using var connection = new Npgsql.NpgsqlConnection(Fixture.ConnectionString);
            await connection.OpenAsync();
            await using var command = new Npgsql.NpgsqlCommand("SELECT quantity, balance_after FROM inventory.stock_movements WHERE variant_id = @v ORDER BY created_at, id", connection);
            command.Parameters.AddWithValue("v", item.Id);
            var list = new List<(decimal Quantity, decimal Balance)>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add((reader.GetDecimal(0), reader.GetDecimal(1)));
            }

            return list;
        });
        var running = 0m;
        foreach (var (quantity, balance) in rows)
        {
            running += quantity;
            balance.ShouldBe(running);
        }

        rows.Count.ShouldBeGreaterThan(10);
    }

    // ---- concurrency ----

    [Fact]
    public async Task Fifty_simultaneous_exits_over_ten_units_succeed_exactly_ten_times_and_leave_zero()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Carrera");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");

        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")])));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(10);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(40);
        (await OnHandAsync(branch, item.Id)).ShouldBe(0m);
        (await MovementSumAsync(branch, item.Id)).ShouldBe(0m);
        (await MovementCountAsync(item.Id, "ADJUSTMENT_OUT")).ShouldBe(10);
        (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments WHERE status = 'POSTED' AND reason_code = 'DAMAGE'")).ShouldBe(10);
    }

    [Fact]
    public async Task Adjustments_touching_the_same_variants_in_opposite_order_do_not_deadlock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Orden A");
        var b = await CreateVariantAsync(admin, "Orden B");
        await ReceiveAsync(admin, branch, a.Id, "100");
        await ReceiveAsync(admin, branch, b.Id, "100");

        var tasks = Enumerable.Range(0, 20).Select(i => AdjustAsync(admin, branch, "DAMAGE", i % 2 == 0 ? [Line(a.Id, "-1"), Line(b.Id, "-1")] : [Line(b.Id, "-1"), Line(a.Id, "-1")]));
        var responses = await Task.WhenAll(tasks);

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
        (await OnHandAsync(branch, a.Id)).ShouldBe(80m);
        (await OnHandAsync(branch, b.Id)).ShouldBe(80m);
    }
}
