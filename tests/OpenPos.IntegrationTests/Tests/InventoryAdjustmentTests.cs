// SPDX-License-Identifier: AGPL-3.0-or-later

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
        Assert.Equal(HttpStatusCode.OK, (await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nVAS-1,10,500\n")).StatusCode);

        var response = await AdjustAsync(supervisor, branch, "DAMAGE", [Line(vaso.Id, "-2")]);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal("POSTED", body["status"]!.GetValue<string>());
        Assert.Equal("AJ-000001", body["code"]!.GetValue<string>());
        Assert.Equal("-2.000", body["lines"]![0]!["quantity_delta"]!.GetValue<string>());
        Assert.Equal("500.0000", body["lines"]![0]!["unit_cost"]!.GetValue<string>()); // the average at which the stock left
        Assert.Equal(8m, (await OnHandAsync(branch, vaso.Id)));

        var movements = await ReadAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={branch}"));
        var latest = movements["data"]![0]!;
        Assert.Equal("ADJUSTMENT_OUT", latest["type"]!.GetValue<string>());
        Assert.Equal("-2.000", latest["quantity"]!.GetValue<string>());
        Assert.Equal("8.000", latest["balance_after"]!.GetValue<string>());
        Assert.Equal(user.Id, latest["created_by"]!.GetValue<Guid>());
        Assert.Equal("ADJUSTMENT", latest["source_type"]!.GetValue<string>());
        Assert.Equal("DAMAGE", latest["reason_code"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_draft_writes_no_movements_until_it_is_posted_and_can_be_posted_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Taza");
        await ReceiveAsync(admin, branch, item.Id, "5");

        var draft = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")], post: false));
        Assert.Equal("DRAFT", draft["status"]!.GetValue<string>());
        Assert.Equal(5m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0, (await MovementCountAsync(item.Id, "ADJUSTMENT_OUT")));

        var posted = await admin.PostAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/post", null);

        Assert.True(HttpStatusCode.OK == posted.StatusCode, await posted.Content.ReadAsStringAsync());
        Assert.Equal("POSTED", (await ReadAsync(posted))["status"]!.GetValue<string>());
        Assert.Equal(4m, (await OnHandAsync(branch, item.Id)));

        var again = await admin.PostAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/post", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("INVALID_STATE", (await CodeOf(again)));
        Assert.Equal(4m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task A_reason_is_mandatory_and_Otro_needs_a_note_of_ten_characters()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Plato");
        await ReceiveAsync(admin, branch, item.Id, "5");

        var none = await AdjustAsync(admin, branch, null, [Line(item.Id, "-1")]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, none.StatusCode);
        Assert.Equal("REASON_REQUIRED", (await CodeOf(none)));

        var shortNote = await AdjustAsync(admin, branch, "OTHER", [Line(item.Id, "-1")], note: "poco");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortNote.StatusCode);
        Assert.Equal("REASON_REQUIRED", (await CodeOf(shortNote)));

        var unknown = await AdjustAsync(admin, branch, "NOPE", [Line(item.Id, "-1")]);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(admin, branch, "OTHER", [Line(item.Id, "-1")], note: "se cayó al piso")).StatusCode);
        Assert.Equal(4m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task The_reason_catalog_is_seeded_and_an_out_reason_rejects_entries()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Cuchara");

        var reasons = (await ReadAsync(await admin.GetAsync("/api/v1/adjustment-reasons")))["data"]!.AsArray();
        Assert.Equal(new[] { "DAMAGE", "EXPIRY", "THEFT", "INTERNAL_USE", "CORRECTION", "OTHER" }, reasons.Select(node => node!["code"]!.GetValue<string>()));
        Assert.True(reasons.Single(node => node!["code"]!.GetValue<string>() == "OTHER")!["requires_note"]!.GetValue<bool>());

        var response = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "3", "10")]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, (await MovementCountAsync(item.Id)));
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

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var (code, body) = await ProblemAsync(response);
        Assert.Equal("INSUFFICIENT_STOCK", code);
        var variants = body["variants"]!.AsArray();
        Assert.Equal(2, variants.Count);
        Assert.Equal("3.000", variants.Single(node => node!["sku"]!.GetValue<string>() == "INS-A")!["available"]!.GetValue<string>());
        Assert.Equal("5.000", variants.Single(node => node!["sku"]!.GetValue<string>() == "INS-A")!["requested"]!.GetValue<string>());
        Assert.Equal("1.000", variants.Single(node => node!["sku"]!.GetValue<string>() == "INS-B")!["available"]!.GetValue<string>());
        Assert.Contains("INS-A", body["detail"]!.GetValue<string>());
        Assert.Equal(10m, (await OnHandAsync(branch, c.Id)));
        Assert.Equal(3m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(outboxBefore, (await OutboxCountAsync("stock.movement_recorded")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments WHERE reason_code = 'DAMAGE'")));
    }

    [Fact]
    public async Task A_variant_that_allows_negative_stock_can_go_below_zero()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Insumo", allowNegative: true);

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "-3")]);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(-3m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task A_variant_that_does_not_track_stock_cannot_be_adjusted()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var service = await CreateVariantAsync(admin, "Servicio", trackStock: false);

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(service.Id, "1", "10")]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("NOT_TRACKED", (await CodeOf(response)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments")));
    }

    [Fact]
    public async Task An_unknown_variant_is_not_found()
    {
        var (admin, branch) = await AdminAndBranchAsync();

        var response = await AdjustAsync(admin, branch, "CORRECTION", [Line(Guid.NewGuid(), "1", "10")]);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Entries_recompute_the_weighted_average_cost_and_exits_use_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Café", "CAF-1");

        await ReceiveAsync(admin, branch, item.Id, "10", "100");
        await ReceiveAsync(admin, branch, item.Id, "10", "200");
        Assert.Equal(150m, (await AvgCostAsync(branch, item.Id)));
        var exit = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")]));
        Assert.Equal("150.0000", exit["lines"]![0]!["unit_cost"]!.GetValue<string>());

        var stock = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=caf"));
        var row = stock["data"]!.AsArray().Single()!;
        Assert.Equal("CAF-1", row["sku"]!.GetValue<string>());
        Assert.Equal("150.0000", row["avg_cost"]!.GetValue<string>());
        Assert.Equal("16.000", row["on_hand"]!.GetValue<string>());
        Assert.Equal("16.000", row["available"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_entry_without_a_cost_keeps_the_average_and_falls_back_to_the_catalog_cost_for_the_first_one()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Azúcar", cost: "800.0000");

        await ReceiveAsync(admin, branch, item.Id, "10", unitCost: null);
        Assert.Equal(800m, (await AvgCostAsync(branch, item.Id)));
        await ReceiveAsync(admin, branch, item.Id, "5", unitCost: null);
        Assert.Equal(800m, (await AvgCostAsync(branch, item.Id)));
    }

    [Fact]
    public async Task A_posted_adjustment_can_be_reversed_by_an_inverse_adjustment_that_references_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Jarra");
        await ReceiveAsync(admin, branch, item.Id, "10", "300");
        var original = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")]));
        var originalId = original["id"]!.GetValue<Guid>();
        Assert.Equal(6m, (await OnHandAsync(branch, item.Id)));

        var response = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{originalId}/reverse", new { note = "conteo equivocado" });

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var reversal = await ReadAsync(response);
        Assert.Equal(originalId, reversal["reverses_id"]!.GetValue<Guid>());
        Assert.Equal("POSTED", reversal["status"]!.GetValue<string>());
        Assert.Equal("4.000", reversal["lines"]![0]!["quantity_delta"]!.GetValue<string>());
        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(300m, (await AvgCostAsync(branch, item.Id)));
        Assert.Equal("REVERSED", (await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments/{originalId}")))["status"]!.GetValue<string>());

        var second = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{originalId}/reverse", new { });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("INVALID_STATE", (await CodeOf(second)));

        var reverseTheReversal = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{reversal["id"]!.GetValue<Guid>()}/reverse", new { });
        Assert.Equal(HttpStatusCode.Conflict, reverseTheReversal.StatusCode);
        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task A_draft_cannot_be_reversed_and_reversing_an_entry_that_was_consumed_is_insufficient_stock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Bandeja");
        var draft = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "5", "10")], post: false));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{draft["id"]!.GetValue<Guid>()}/reverse", new { })).StatusCode);

        var entry = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "5", "10")]));
        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")])).StatusCode);

        var response = await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{entry["id"]!.GetValue<Guid>()}/reverse", new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("INSUFFICIENT_STOCK", (await CodeOf(response)));
        Assert.Equal("POSTED", (await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments/{entry["id"]!.GetValue<Guid>()}")))["status"]!.GetValue<string>());
        Assert.Equal(1m, (await OnHandAsync(branch, item.Id)));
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

        Assert.Equal(new[] { "AJ-000003", "AJ-000002" }, page["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
        var next = await ReadAsync(await admin.GetAsync($"/api/v1/stock-adjustments?branch_id={branch}&limit=2&cursor={Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>())}"));
        Assert.Equal(new[] { "AJ-000001" }, next["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
        Assert.Null(next["next_cursor"]);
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
        Assert.True(HttpStatusCode.Created == small.StatusCode, await small.Content.ReadAsStringAsync());

        var big = await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-2")]); // 600,000

        Assert.Equal(HttpStatusCode.Forbidden, big.StatusCode);
        var (code, body) = await ProblemAsync(big);
        Assert.Equal("ADJUSTMENT_APPROVAL_REQUIRED", code);
        Assert.Equal("500000.0000", body["threshold"]!.GetValue<string>());
        Assert.Equal("600000.0000", body["value"]!.GetValue<string>());
        Assert.Equal(9m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal("inventory.adjust.approve", (await DeniedAuditAsync("ADJUSTMENT_APPROVAL_REQUIRED"))!["permission"]!.GetValue<string>());

        // The approve permission (or an administrator) posts it directly.
        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-2")])).StatusCode);
        Assert.Equal(7m, (await OnHandAsync(branch, item.Id)));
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
        Assert.True(HttpStatusCode.OK == tokenResponse.StatusCode, await tokenResponse.Content.ReadAsStringAsync());
        var token = (await ReadAsync(tokenResponse))["override_token"]!.GetValue<string>();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/stock-adjustments")
        {
            Content = JsonContent.Create(new { branch_id = branch, reason_code = "THEFT", post = true, lines = new[] { Line(item.Id, "-2") } }),
        };
        request.Headers.Add("X-Override-Token", token);
        var response = await clerk.SendAsync(request);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(3m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(1, (await ScalarAsync<long>(
            "SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.posted' AND authorized_by = @sup",
            ("sup", supervisor.Id))));

        // The token is single use.
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/stock-adjustments")
        {
            Content = JsonContent.Create(new { branch_id = branch, reason_code = "THEFT", post = true, lines = new[] { Line(item.Id, "-2") } }),
        };
        replay.Headers.Add("X-Override-Token", token);
        var again = await clerk.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
        Assert.Equal(3m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task The_approval_threshold_is_configurable_and_defaults_to_500000()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Mesa");
        await ReceiveAsync(admin, branch, item.Id, "10", "100000");
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");

        Assert.Equal("500000.0000", (await ReadAsync(await clerk.GetAsync("/api/v1/settings/inventory")))["adjustment_approval_threshold"]!.GetValue<string>());
        var forbidden = await PutLatestAsync(clerk, "/api/v1/settings/inventory", new { adjustment_approval_threshold = "100000.0000" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-5")])).StatusCode); // exactly 500,000: not above
        var updated = await PutLatestAsync(admin, "/api/v1/settings/inventory", new { adjustment_approval_threshold = "100000.0000" });
        Assert.True(HttpStatusCode.OK == updated.StatusCode, await updated.Content.ReadAsStringAsync());

        var blocked = await AdjustAsync(clerk, branch, "DAMAGE", [Line(item.Id, "-2")]); // 200,000
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("ADJUSTMENT_APPROVAL_REQUIRED", (await CodeOf(blocked)));
    }

    // ---- initial stock ----

    [Fact]
    public async Task Initial_stock_creates_INITIAL_movements_with_the_cost_and_is_allowed_only_once_per_variant()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Gaseosa", "INI-A");
        var b = await CreateVariantAsync(admin, "Agua", "INI-B", cost: "700.0000");

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nINI-A,12,1500.5\nini-b,6,\n");

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal(2, body["rows"]!.GetValue<int>());
        Assert.Equal(2, body["applied"]!.GetValue<int>());
        Assert.Equal(12m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(1500.5m, (await AvgCostAsync(branch, a.Id)));
        Assert.Equal(700m, (await AvgCostAsync(branch, b.Id))); // no cost in the file: the catalog cost
        Assert.Equal(1, (await MovementCountAsync(a.Id, "INITIAL")));
        Assert.Equal("INITIAL_IMPORT", (await ScalarAsync<string>("SELECT source_type FROM inventory.stock_movements WHERE variant_id = @v", ("v", a.Id))));

        var second = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nINI-A,5,1\n");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var (code, problem) = await ProblemAsync(second);
        Assert.Equal("INITIAL_STOCK_NOT_ALLOWED", code);
        Assert.Equal("rows[1].sku", problem["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal(12m, (await OnHandAsync(branch, a.Id)));
    }

    [Fact]
    public async Task Initial_stock_is_not_allowed_after_any_other_movement_and_the_import_is_all_or_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var used = await CreateVariantAsync(admin, "Usado", "ALL-1");
        var fresh = await CreateVariantAsync(admin, "Nuevo", "ALL-2");
        await ReceiveAsync(admin, branch, used.Id, "1");

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nALL-2,10,100\nALL-1,5,100\n");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("INITIAL_STOCK_NOT_ALLOWED", (await CodeOf(response)));
        Assert.Equal(0, (await MovementCountAsync(fresh.Id)));
    }

    [Fact]
    public async Task Initial_stock_reports_every_bad_row_and_writes_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var ok = await CreateVariantAsync(admin, "Bueno", "BAD-1");
        await CreateVariantAsync(admin, "Servicio", "BAD-SVC", trackStock: false);

        var response = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nBAD-1,5,10\nNOPE,1,1\nBAD-SVC,1,1\nBAD-1,2,2\n");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var (code, body) = await ProblemAsync(response);
        Assert.Equal("VALIDATION_FAILED", code);
        var errors = body["errors"]!.AsArray().Select(node => (Field: node!["field"]!.GetValue<string>(), Code: node["code"]!.GetValue<string>())).ToList();
        Assert.Contains(("rows[2].sku", "SKU_NOT_FOUND"), errors);
        Assert.Contains(("rows[3].sku", "NOT_TRACKED"), errors);
        Assert.Contains(("rows[4].sku", "DUPLICATE_SKU"), errors);
        Assert.Equal(0, (await MovementCountAsync(ok.Id)));
    }

    [Fact]
    public async Task Initial_stock_accepts_semicolons_and_rejects_a_missing_header_or_bad_encoding()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Semi", "SEM-1");

        Assert.Equal(HttpStatusCode.OK, (await ImportInitialStockAsync(admin, branch, "sku;quantity;unit_cost\nSEM-1;3;10\n")).StatusCode);
        Assert.Equal(3m, (await OnHandAsync(branch, item.Id)));

        var noHeader = await ImportInitialStockAsync(admin, branch, "foo,bar\n1,2\n");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noHeader.StatusCode);
        Assert.Equal("MISSING_HEADER", (await CodeOf(noHeader)));

        using var form = new MultipartFormDataContent { { new ByteArrayContent([0xFF, 0xFE, 0x00, 0xC3, 0x28]), "file", "stock.csv" } };
        var encoding = await admin.PostAsync($"/api/v1/imports/initial-stock?branch_id={branch}", form);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, encoding.StatusCode);
        Assert.Equal("INVALID_ENCODING", (await CodeOf(encoding)));
    }

    // ---- idempotency of the stock-movement POSTs (INV-01, 0.1) ----

    [Fact]
    public async Task Posting_a_draft_twice_with_the_same_key_returns_the_original_response_and_moves_stock_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Idem post");
        var draft = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "5", "1000")], post: false));
        var id = draft["id"]!.GetValue<Guid>();
        var key = Guid.NewGuid().ToString();

        var first = await PostWithKeyAsync(admin, $"/api/v1/stock-adjustments/{id}/post", key);
        var retry = await PostWithKeyAsync(admin, $"/api/v1/stock-adjustments/{id}/post", key);
        var withoutKey = await PostWithKeyAsync(admin, $"/api/v1/stock-adjustments/{id}/post", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal("POSTED", (await ReadAsync(retry))["status"]!.GetValue<string>());
        Assert.Equal(5m, await OnHandAsync(branch, item.Id));
        Assert.Equal(1, await MovementCountAsync(item.Id));
        Assert.Equal("INVALID_STATE", await CodeOf(withoutKey));
    }

    [Fact]
    public async Task Reversing_twice_with_the_same_key_returns_the_original_reversal_and_reverses_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Idem reverse");
        var original = await ReadAsync(await AdjustAsync(admin, branch, "CORRECTION", [Line(item.Id, "4", "1000")]));
        var url = $"/api/v1/stock-adjustments/{original["id"]!.GetValue<Guid>()}/reverse";
        var key = Guid.NewGuid().ToString();

        var first = await PostWithKeyAsync(admin, url, key);
        var retry = await PostWithKeyAsync(admin, url, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal((await ReadAsync(first))["id"]!.GetValue<Guid>(), (await ReadAsync(retry))["id"]!.GetValue<Guid>());
        Assert.Equal(0m, await OnHandAsync(branch, item.Id));
        Assert.Equal(2, await MovementCountAsync(item.Id));
        Assert.Equal("INVALID_STATE", await CodeOf(await PostWithKeyAsync(admin, url, null)));
    }

    [Fact]
    public async Task Importing_initial_stock_twice_with_the_same_key_and_file_loads_once_and_another_file_conflicts()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Idem import", "IDEM-1");
        var key = Guid.NewGuid().ToString();
        const string file = "sku,quantity,unit_cost\nIDEM-1,7,10\n";

        var first = await ImportInitialStockAsync(admin, branch, file, key);
        var retry = await ImportInitialStockAsync(admin, branch, file, key);
        var other = await ImportInitialStockAsync(admin, branch, "sku,quantity,unit_cost\nIDEM-1,9,10\n", key);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
        Assert.Equal(7m, await OnHandAsync(branch, item.Id));
        Assert.Equal(1, await MovementCountAsync(item.Id, "INITIAL"));
        Assert.Equal((HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT"), (other.StatusCode, await CodeOf(other)));
    }

    private static async Task<HttpResponseMessage> PostWithKeyAsync(HttpClient client, string url, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { }) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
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

        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(admin, branch, "DAMAGE", [Line(a.Id, "-1"), Line(b.Id, "-1"), Line(c.Id, "-1")])).StatusCode);

        Assert.Equal(movementsBefore + 3, (await OutboxCountAsync("stock.movement_recorded")));
        Assert.Equal(adjustedBefore + 1, (await OutboxCountAsync("stock.adjusted")));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'stock.movement_recorded' ORDER BY occurred_at DESC LIMIT 1");
        Assert.Equal("ADJUSTMENT_OUT", JsonNode.Parse(payload!)!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_stock_events_are_dispatched_by_the_outbox_processor()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Despacho", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-3")]);
        await SellAsync(branch, Guid.NewGuid(), true, (item.Id, 9m));
        Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NULL"))) > 0);

        Assert.True(((await DispatchOutboxAsync())) > 0);

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NULL")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE last_error IS NOT NULL")));
        Assert.Equal(1, (await OutboxCountAsync("stock.negative_detected")));
    }

    [Fact]
    public async Task Every_post_and_reversal_is_audited_with_the_actor()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Auditado");
        await ReceiveAsync(admin, branch, item.Id, "5");
        var posted = await ReadAsync(await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")]));
        await admin.PostAsJsonAsync($"/api/v1/stock-adjustments/{posted["id"]!.GetValue<Guid>()}/reverse", new { });

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.posted' AND entity_id = @id", ("id", posted["id"]!.GetValue<string>()))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.adjustment.reversed'")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action LIKE 'inventory.adjustment.%' AND actor_id IS NULL")));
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

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal((await ReadAsync(first))["id"]!.GetValue<Guid>(), (await ReadAsync(second))["id"]!.GetValue<Guid>());
        Assert.Equal(3m, (await OnHandAsync(branch, item.Id)));

        var different = await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")], idempotencyKey: key);
        Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);
        Assert.Equal("IDEMPOTENCY_CONFLICT", (await CodeOf(different)));
    }

    [Fact]
    public async Task A_cashier_reads_stock_but_cannot_adjust_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Leche", "LEC-1");
        await ReceiveAsync(admin, branch, item.Id, "7");
        var cashier = await CreateCashierClientAsync();

        var stock = await cashier.Client.GetAsync("/api/v1/stock"); // branch from the token
        Assert.True(HttpStatusCode.OK == stock.StatusCode, await stock.Content.ReadAsStringAsync());
        Assert.Equal("7.000", (await ReadAsync(stock))["data"]![0]!["on_hand"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Forbidden, (await AdjustAsync(cashier.Client, branch, "DAMAGE", [Line(item.Id, "-1")])).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportInitialStockAsync(cashier.Client, branch, "sku,quantity\nLEC-1,1\n")).StatusCode);
        Assert.Equal(7m, (await OnHandAsync(branch, item.Id)));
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
            seen.AddRange(page["data"]!.AsArray().Select(node => node!["quantity"]!.GetValue<string>()));
            cursor = page["next_cursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        Assert.Equal(new[] { "5.000", "4.000", "3.000", "2.000", "1.000" }, seen);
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
        Assert.Equal(new[] { "LST-1" }, lowOnly["data"]!.AsArray().Select(node => node!["sku"]!.GetValue<string>()));
        Assert.True(lowOnly["data"]![0]!["is_low"]!.GetValue<bool>());
        Assert.Equal("5.000", lowOnly["data"]![0]!["threshold"]!.GetValue<string>());

        var arroz = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=ARROZ"));
        Assert.Equal(new[] { "LST-1", "LST-2" }, arroz["data"]!.AsArray().Select(node => node!["sku"]!.GetValue<string>()).Order());
        Assert.Single((await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=lst-3")))["data"]!.AsArray());
        Assert.Empty((await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&q=zzz")))["data"]!.AsArray());

        var paged = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&limit=2"));
        Assert.Equal(2, paged["data"]!.AsArray().Count);
        Assert.NotNull(paged["next_cursor"]);
        var rest = await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}&limit=2&cursor={Uri.EscapeDataString(paged["next_cursor"]!.GetValue<string>())}"));
        Assert.Single(rest["data"]!.AsArray());
    }

    // ---- ledger integrity ----

    [Fact]
    public async Task The_application_role_can_read_and_insert_movements_but_not_update_them()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Libro mayor");
        await ReceiveAsync(admin, branch, item.Id, "3");

        // The migration revokes UPDATE and DELETE on the ledger from the restricted role the application is meant to connect with.
        Assert.True((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'INSERT')")));
        Assert.False((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'UPDATE')")));
        Assert.False((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_movements', 'DELETE')")));
        Assert.True((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'inventory.stock_levels', 'UPDATE')")));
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
                        Assert.True((await WithLedgerAsync(ledger => ledger.ReverseSaleAsync(sales[index]))).IsSuccess);
                    }

                    break;
            }

            Assert.True((await MovementSumAsync(branch, item.Id)) == ((await OnHandAsync(branch, item.Id))), $"after step {step}");
        }

        Assert.True(saleNumber > 0);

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
            Assert.Equal(running, balance);
        }

        Assert.True(rows.Count > 10);
    }

    // ---- concurrency ----

    [Fact]
    public async Task Fifty_simultaneous_exits_over_ten_units_succeed_exactly_ten_times_and_leave_zero()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Carrera");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");

        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")])));

        Assert.Equal(10, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.Equal(40, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0m, (await MovementSumAsync(branch, item.Id)));
        Assert.Equal(10, (await MovementCountAsync(item.Id, "ADJUSTMENT_OUT")));
        Assert.Equal(10, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_adjustments WHERE status = 'POSTED' AND reason_code = 'DAMAGE'")));
    }

    [Fact]
    public async Task Adjustments_touching_the_same_variants_in_opposite_order_do_not_deadlock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Orden A");
        var b = await CreateVariantAsync(admin, "Orden B");
        await ReceiveAsync(admin, branch, a.Id, "100");
        await ReceiveAsync(admin, branch, b.Id, "100");

        var tasks = Enumerable.Range(0, 20).Select(index => AdjustAsync(admin, branch, "DAMAGE", index % 2 == 0 ? [Line(a.Id, "-1"), Line(b.Id, "-1")] : [Line(b.Id, "-1"), Line(a.Id, "-1")]));
        var responses = await Task.WhenAll(tasks);

        Assert.True(responses.All(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.Equal(80m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(80m, (await OnHandAsync(branch, b.Id)));
    }
}
