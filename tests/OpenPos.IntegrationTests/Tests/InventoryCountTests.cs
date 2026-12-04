// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>INV-04: physical counts (scope, SET/ADD, blind count, uncounted policy, approval, COUNT_ADJUST posting).</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryCountTests(OpenPosFixture fixture) : StockDocumentTestBase(fixture)
{
    private async Task<JsonNode> CreateCountAsync(HttpClient client, Guid branch, string scope = "FULL", IEnumerable<Guid>? variantIds = null, string? note = null) =>
        await OkBodyAsync(await SendAsync(client, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope, variant_ids = variantIds?.ToArray(), note }), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> PutLinesAsync(HttpClient client, Guid countId, string mode, params object[] items) =>
        SendAsync(client, HttpMethod.Put, $"/api/v1/stock-counts/{countId}/lines", new { mode, items });

    private static object ById(Guid variantId, string quantity) => new { variant_id = variantId, quantity };

    private static object ByCode(string code, string quantity) => new { code, quantity };

    private static Task<HttpResponseMessage> ActionAsync(HttpClient client, Guid countId, string action, object? body = null, string? ifMatch = null, string? key = null, string? overrideToken = null) =>
        SendAsync(client, HttpMethod.Post, $"/api/v1/stock-counts/{countId}/{action}", body, ifMatch, key, overrideToken);

    private async Task<JsonNode> GetCountAsync(HttpClient client, Guid id, string query = "") =>
        await OkBodyAsync(await client.GetAsync($"/api/v1/stock-counts/{id}{query}"));

    private async Task<string> OverrideTokenAsync(HttpClient client, TestUser supervisor, string permission)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission }, Json);
        return (await OkBodyAsync(response))["override_token"]!.GetValue<string>();
    }

    [Fact]
    public async Task A_sale_after_counting_is_not_counted_twice_Gherkin_Venta_durante_el_conteo()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso", "VAS-1");
        await ReceiveAsync(admin, branch, vaso.Id, "10");
        var count = await CreateCountAsync(admin, branch);
        var id = count["id"]!.GetValue<Guid>();
        Assert.Equal("OPEN", count["status"]!.GetValue<string>());
        Assert.Equal("CNT-000001", count["code"]!.GetValue<string>());

        var counted = await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ByCode("vas-1", "9")));
        Assert.Equal("10.000", counted["updated"]![0]!["expected_quantity"]!.GetValue<string>());
        Assert.Equal("9.000", counted["updated"]![0]!["counted_quantity"]!.GetValue<string>());
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (vaso.Id, 1m))).IsSuccess);
        Assert.Equal(9m, await OnHandAsync(branch, vaso.Id));

        await OkBodyAsync(await ActionAsync(admin, id, "submit"));
        var posted = await OkBodyAsync(await ActionAsync(admin, id, "post"));

        Assert.Equal("POSTED", posted["status"]!.GetValue<string>());
        Assert.Equal(8m, await OnHandAsync(branch, vaso.Id));
        var movements = await ReadAsync(await admin.GetAsync($"/api/v1/stock/{vaso.Id}/movements?branch_id={branch}"));
        var adjust = movements["data"]!.AsArray().Single(node => node!["type"]!.GetValue<string>() == "COUNT_ADJUST")!;
        Assert.Equal("-1.000", adjust["quantity"]!.GetValue<string>());
        Assert.Equal("STOCK_COUNT", adjust["source_type"]!.GetValue<string>());
        Assert.Equal(id, adjust["source_id"]!.GetValue<Guid>());
        Assert.Equal("COUNT", adjust["reason_code"]!.GetValue<string>());
        var line = posted["lines"]!["data"]![0]!;
        Assert.Equal("-1.000", line["difference"]!.GetValue<string>());
        Assert.Equal("1000.0000", line["unit_cost_at_post"]!.GetValue<string>());
        Assert.Equal(adjust["id"]!.GetValue<Guid>(), line["movement_id"]!.GetValue<Guid>());
        await AssertLedgerBalancedAsync(branch, vaso.Id);

        var payload = JsonNode.Parse((await LastEventPayloadAsync("stock.count_posted"))!)!;
        Assert.Equal(1, payload["lines_adjusted"]!.GetValue<int>());
        Assert.Equal("0.000", payload["units_in"]!.GetValue<string>());
        Assert.Equal("1.000", payload["units_out"]!.GetValue<string>());
        Assert.Equal("-1000.0000", payload["value_difference"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.count.posted' AND entity_id = @id", ("id", id.ToString())));
    }

    [Fact]
    public async Task Only_one_count_can_be_open_or_submitted_per_branch()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var north = await CreateBranchAsync(admin, "NORTE");
        var first = await CreateCountAsync(admin, branch);
        var id = first["id"]!.GetValue<Guid>();

        var duplicate = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "FULL" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("COUNT_ALREADY_OPEN", await CodeOf(duplicate));

        await OkBodyAsync(await ActionAsync(admin, id, "submit"));
        Assert.Equal("COUNT_ALREADY_OPEN", await CodeOf(await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "FULL" })));

        await CreateCountAsync(admin, north); // another branch is independent
        await OkBodyAsync(await ActionAsync(admin, id, "cancel"));
        var next = await CreateCountAsync(admin, branch);
        Assert.Equal("CNT-000002", next["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Two_simultaneous_counts_in_one_branch_leave_exactly_one()
    {
        var (admin, branch) = await AdminAndBranchAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "FULL" })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_counts WHERE branch_id = @b", ("b", branch)));
    }

    [Fact]
    public async Task While_OPEN_a_caller_without_count_approve_gets_a_blind_count()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso ciego", "BLI-1");
        await ReceiveAsync(admin, branch, vaso.Id, "10");
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");
        var id = (await CreateCountAsync(clerk, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(clerk, id, "SET", ById(vaso.Id, "7")));

        var blind = await GetCountAsync(clerk, id);
        var line = blind["lines"]!["data"]![0]!;
        Assert.Equal("7.000", line["counted_quantity"]!.GetValue<string>());
        Assert.Null(line["expected_quantity"]);
        Assert.Null(line["difference"]);
        Assert.Null(blind["lines_with_difference"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await clerk.GetAsync($"/api/v1/stock-counts/{id}?filter[difference]=true")).StatusCode);
        var listed = await ReadAsync(await clerk.GetAsync($"/api/v1/stock-counts?branch_id={branch}"));
        Assert.Null(listed["data"]![0]!["lines_with_difference"]);
        var recorded = await OkBodyAsync(await PutLinesAsync(clerk, id, "SET", ById(vaso.Id, "6")));
        Assert.Null(recorded["updated"]![0]!["expected_quantity"]);

        var approver = await GetCountAsync(admin, id);
        Assert.Equal("10.000", approver["lines"]!["data"]![0]!["expected_quantity"]!.GetValue<string>());
        Assert.Equal("-4.000", approver["lines"]!["data"]![0]!["difference"]!.GetValue<string>());
        Assert.Equal(1, approver["lines_with_difference"]!.GetValue<int>());

        await OkBodyAsync(await ActionAsync(clerk, id, "submit"));
        var reviewed = await GetCountAsync(clerk, id);
        Assert.Equal("10.000", reviewed["lines"]!["data"]![0]!["expected_quantity"]!.GetValue<string>());
        Assert.Equal("-4.000", reviewed["lines"]!["data"]![0]!["difference"]!.GetValue<string>());
    }

    [Fact]
    public async Task SET_replaces_and_ADD_sums_and_both_retake_the_on_hand_snapshot()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso escaneado", "SCN-1");
        await ReceiveAsync(admin, branch, vaso.Id, "10");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();

        await OkBodyAsync(await PutLinesAsync(admin, id, "ADD", ByCode("SCN-1", "1"), ByCode("scn-1", "1")));
        var added = await OkBodyAsync(await PutLinesAsync(admin, id, "add", ById(vaso.Id, "3")));
        Assert.Equal("5.000", added["updated"]![0]!["counted_quantity"]!.GetValue<string>());

        await ReceiveAsync(admin, branch, vaso.Id, "2"); // on_hand 12 now
        var replaced = await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "11")));
        Assert.Equal("11.000", replaced["updated"]![0]!["counted_quantity"]!.GetValue<string>());
        Assert.Equal("12.000", replaced["updated"]![0]!["expected_quantity"]!.GetValue<string>());
        var lines = (await GetCountAsync(admin, id))["lines"]!["data"]!.AsArray();
        Assert.Single(lines);
        Assert.NotNull(lines[0]!["counted_at"]);
    }

    [Fact]
    public async Task Items_are_validated_the_code_must_exist_and_quantities_follow_the_product_rules()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso regla", "RUL-1");
        var service = await CreateVariantAsync(admin, "Servicio", "SRV-1", trackStock: false);
        await ReceiveAsync(admin, branch, vaso.Id, "10");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();

        var untracked = await PutLinesAsync(admin, id, "SET", ById(service.Id, "1"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, untracked.StatusCode);
        Assert.Equal("NOT_TRACKED", await CodeOf(untracked));

        foreach (var invalid in new[] { "-1", "1.5" })
        {
            var response = await PutLinesAsync(admin, id, "SET", ById(vaso.Id, invalid));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("INVALID_QUANTITY", await CodeOf(response));
        }

        Assert.Equal("CODE_NOT_FOUND", await CodeOf(await PutLinesAsync(admin, id, "SET", ByCode("NOPE-999", "1"))));
        Assert.Equal(HttpStatusCode.BadRequest, (await PutLinesAsync(admin, id, "SET", new { variant_id = vaso.Id, code = "RUL-1", quantity = "1" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutLinesAsync(admin, id, "SET", new { quantity = "1" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutLinesAsync(admin, id, "REPLACE", ById(vaso.Id, "1"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutLinesAsync(admin, id, "SET")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutLinesAsync(admin, id, "SET", Enumerable.Range(0, 501).Select(_ => ById(vaso.Id, "1")).ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutLinesAsync(admin, Guid.NewGuid(), "SET", ById(vaso.Id, "1"))).StatusCode);
        Assert.Null((await GetCountAsync(admin, id))["lines"]!["data"]![0]!["counted_quantity"]);
    }

    [Fact]
    public async Task A_full_count_covers_the_variants_with_stock_and_a_partial_one_only_those_named_plus_the_added()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Con stock A", "SCP-A");
        var b = await CreateVariantAsync(admin, "Con stock B", "SCP-B");
        var never = await CreateVariantAsync(admin, "Sin stock", "SCP-N");
        await ReceiveAsync(admin, branch, a.Id, "3");
        await ReceiveAsync(admin, branch, b.Id, "4");

        var full = await CreateCountAsync(admin, branch);
        Assert.Equal(2, full["lines_total"]!.GetValue<int>());
        var fullId = full["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, fullId, "SET", ById(never.Id, "2"))); // a variant outside the scope joins it
        Assert.Equal(3, (await GetCountAsync(admin, fullId))["lines_total"]!.GetValue<int>());
        await OkBodyAsync(await ActionAsync(admin, fullId, "cancel"));

        var partial = await CreateCountAsync(admin, branch, "PARTIAL", [a.Id]);
        Assert.Equal(1, partial["lines_total"]!.GetValue<int>());
        var partialId = partial["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, partialId, "SET", ById(b.Id, "4")));
        Assert.Equal(2, (await GetCountAsync(admin, partialId))["lines_total"]!.GetValue<int>());
        await OkBodyAsync(await ActionAsync(admin, partialId, "cancel"));

        var noVariants = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "PARTIAL" });
        Assert.Equal(HttpStatusCode.BadRequest, noVariants.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "HALF" })).StatusCode);
    }

    [Fact]
    public async Task Submitting_with_ZERO_counts_the_uncounted_as_zero_and_IGNORE_leaves_them_alone()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var counted = await CreateVariantAsync(admin, "Contado", "ZER-A");
        var missing = await CreateVariantAsync(admin, "No contado", "ZER-B");
        var empty = await CreateVariantAsync(admin, "Sin existencias", "ZER-C");
        await ReceiveAsync(admin, branch, counted.Id, "5");
        await ReceiveAsync(admin, branch, missing.Id, "4");
        await ReceiveAsync(admin, branch, empty.Id, "1");
        await AdjustAsync(admin, branch, "DAMAGE", [Line(empty.Id, "-1")]); // on_hand 0 but it has a stock level

        var ignored = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, ignored, "SET", ById(counted.Id, "5")));
        var submitted = await OkBodyAsync(await ActionAsync(admin, ignored, "submit", new { uncounted = "IGNORE" }));
        Assert.Equal("IGNORE", submitted["uncounted_policy"]!.GetValue<string>());
        await OkBodyAsync(await ActionAsync(admin, ignored, "post"));
        Assert.Equal(4m, await OnHandAsync(branch, missing.Id));
        Assert.Equal(0, await MovementCountAsync(missing.Id, "COUNT_ADJUST"));

        var zeroed = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, zeroed, "SET", ById(counted.Id, "5")));
        await OkBodyAsync(await ActionAsync(admin, zeroed, "submit", new { uncounted = "ZERO" }));
        var review = await GetCountAsync(admin, zeroed, "?filter[difference]=true");
        var differing = review["lines"]!["data"]!.AsArray();
        Assert.Single(differing);
        Assert.Equal("ZER-B", differing[0]!["sku"]!.GetValue<string>());
        Assert.Equal("-4.000", differing[0]!["difference"]!.GetValue<string>());

        // Reopening undoes the zeros that the policy filled in.
        var reopened = await OkBodyAsync(await ActionAsync(admin, zeroed, "reopen"));
        Assert.Equal("OPEN", reopened["status"]!.GetValue<string>());
        Assert.Equal(1, (await GetCountAsync(admin, zeroed))["lines_counted"]!.GetValue<int>());
        await OkBodyAsync(await ActionAsync(admin, zeroed, "submit", new { uncounted = "ZERO" }));
        await OkBodyAsync(await ActionAsync(admin, zeroed, "post"));

        Assert.Equal(0m, await OnHandAsync(branch, missing.Id));
        Assert.Equal(1, await MovementCountAsync(missing.Id, "COUNT_ADJUST"));
        Assert.Equal(0, await MovementCountAsync(empty.Id, "COUNT_ADJUST"));
        await AssertLedgerBalancedAsync(branch, counted.Id, missing.Id, empty.Id);
    }

    [Fact]
    public async Task A_count_above_the_approval_threshold_needs_count_approve_or_an_override()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var tv = await CreateVariantAsync(admin, "Televisor", "TV-1");
        await ReceiveAsync(admin, branch, tv.Id, "10", "300000");
        var clerk = CreateAuthenticatedClient("inventory.adjust", "inventory.read");

        var small = (await CreateCountAsync(clerk, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(clerk, small, "SET", ById(tv.Id, "9"))); // 300,000: not above the threshold
        await OkBodyAsync(await ActionAsync(clerk, small, "submit"));
        await OkBodyAsync(await ActionAsync(clerk, small, "post"));
        Assert.Equal(9m, await OnHandAsync(branch, tv.Id));

        var big = (await CreateCountAsync(clerk, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(clerk, big, "SET", ById(tv.Id, "4"))); // -5 x 300,000
        await OkBodyAsync(await ActionAsync(clerk, big, "submit"));
        var denied = await ActionAsync(clerk, big, "post");

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var (code, body) = await ProblemAsync(denied);
        Assert.Equal("COUNT_APPROVAL_REQUIRED", code);
        Assert.Equal("500000.0000", body["threshold"]!.GetValue<string>());
        Assert.Equal("1500000.0000", body["value"]!.GetValue<string>());
        Assert.Equal(9m, await OnHandAsync(branch, tv.Id));
        Assert.Equal("SUBMITTED", (await GetCountAsync(clerk, big))["status"]!.GetValue<string>());

        var token = await OverrideTokenAsync(clerk, supervisor, "inventory.count.approve");
        var approved = await OkBodyAsync(await ActionAsync(clerk, big, "post", overrideToken: token));

        Assert.Equal("POSTED", approved["status"]!.GetValue<string>());
        Assert.Equal(supervisor.Id, approved["approved_by"]!.GetValue<Guid>());
        Assert.Equal(4m, await OnHandAsync(branch, tv.Id));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.count.posted' AND authorized_by = @sup", ("sup", supervisor.Id)));
        await AssertLedgerBalancedAsync(branch, tv.Id);

        // The holder of count.approve posts directly.
        var direct = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, direct, "SET", ById(tv.Id, "1")));
        await OkBodyAsync(await ActionAsync(admin, direct, "submit"));
        Assert.NotNull((await OkBodyAsync(await ActionAsync(admin, direct, "post")))["approved_by"]); // 900,000 posted by the holder of count.approve
    }

    [Fact]
    public async Task Posting_reflects_reality_even_when_the_exit_would_leave_negative_stock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso negativo", "NEG-1"); // allow_negative_stock = false
        await ReceiveAsync(admin, branch, vaso.Id, "5");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "4"))); // expected 5, difference -1
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (vaso.Id, 5m))).IsSuccess);
        await OkBodyAsync(await ActionAsync(admin, id, "submit"));

        var posted = await ActionAsync(admin, id, "post");

        Assert.True(HttpStatusCode.OK == posted.StatusCode, await posted.Content.ReadAsStringAsync());
        Assert.Equal(-1m, await OnHandAsync(branch, vaso.Id));
        await AssertLedgerBalancedAsync(branch, vaso.Id);
    }

    [Fact]
    public async Task A_surplus_enters_at_the_current_average_and_does_not_change_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso hallazgo", "SUR-1");
        await ReceiveAsync(admin, branch, vaso.Id, "10", "1000");
        await ReceiveAsync(admin, branch, vaso.Id, "10", "2000"); // avg 1500
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "23")));
        await OkBodyAsync(await ActionAsync(admin, id, "submit"));

        var posted = await OkBodyAsync(await ActionAsync(admin, id, "post"));

        Assert.Equal(23m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal(1500m, await AvgCostAsync(branch, vaso.Id));
        Assert.Equal("1500.0000", posted["lines"]!["data"]![0]!["unit_cost_at_post"]!.GetValue<string>());
        var payload = JsonNode.Parse((await LastEventPayloadAsync("stock.count_posted"))!)!;
        Assert.Equal("3.000", payload["units_in"]!.GetValue<string>());
        Assert.Equal("4500.0000", payload["value_difference"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_count_without_differences_posts_without_movements()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso exacto", "EXA-1");
        await ReceiveAsync(admin, branch, vaso.Id, "6");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "6")));
        await OkBodyAsync(await ActionAsync(admin, id, "submit"));

        var posted = await OkBodyAsync(await ActionAsync(admin, id, "post"));

        Assert.Equal("POSTED", posted["status"]!.GetValue<string>());
        Assert.Equal(0, await MovementCountAsync(vaso.Id, "COUNT_ADJUST"));
        Assert.Equal("0.000", posted["lines"]!["data"]![0]!["difference"]!.GetValue<string>());
        Assert.Equal(0, JsonNode.Parse((await LastEventPayloadAsync("stock.count_posted"))!)!["lines_adjusted"]!.GetValue<int>());
    }

    [Fact]
    public async Task The_state_machine_rejects_actions_the_status_does_not_allow_and_a_posted_count_is_final()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso estados", "STA-1");
        await ReceiveAsync(admin, branch, vaso.Id, "6");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();

        Assert.Equal("COUNT_NOT_EDITABLE", await CodeOf(await ActionAsync(admin, id, "post"))); // OPEN cannot be posted
        Assert.Equal("COUNT_NOT_EDITABLE", await CodeOf(await ActionAsync(admin, id, "reopen")));
        await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "5")));
        await OkBodyAsync(await ActionAsync(admin, id, "submit"));
        var conflict = await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "4"));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("COUNT_NOT_EDITABLE", await CodeOf(conflict));
        Assert.Equal("COUNT_NOT_EDITABLE", await CodeOf(await ActionAsync(admin, id, "submit")));
        await OkBodyAsync(await ActionAsync(admin, id, "post"));

        foreach (var action in new[] { "submit", "reopen", "post", "cancel" })
        {
            var response = await ActionAsync(admin, id, action);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("COUNT_NOT_EDITABLE", await CodeOf(response));
        }

        Assert.Equal(5m, await OnHandAsync(branch, vaso.Id));
        Assert.Equal(1, await MovementCountAsync(vaso.Id, "COUNT_ADJUST"));
        Assert.Equal(HttpStatusCode.NotFound, (await ActionAsync(admin, Guid.NewGuid(), "submit")).StatusCode);
    }

    [Fact]
    public async Task If_Match_is_checked_when_sent_and_every_response_carries_the_ETag()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var created = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "FULL" });
        Assert.Equal("\"1\"", created.Headers.ETag!.Tag);
        var id = (await OkBodyAsync(created, HttpStatusCode.Created))["id"]!.GetValue<Guid>();

        var stale = await ActionAsync(admin, id, "submit", ifMatch: "\"7\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("VERSION_MISMATCH", await CodeOf(stale));
        Assert.Equal(HttpStatusCode.BadRequest, (await ActionAsync(admin, id, "submit", ifMatch: "abc")).StatusCode);

        var submitted = await ActionAsync(admin, id, "submit", ifMatch: "\"1\"");
        Assert.Equal("\"2\"", submitted.Headers.ETag!.Tag);
        Assert.Equal("\"2\"", (await admin.GetAsync($"/api/v1/stock-counts/{id}")).Headers.ETag!.Tag);
        Assert.Equal("VERSION_MISMATCH", await CodeOf(await ActionAsync(admin, id, "post", ifMatch: "\"1\"")));
        Assert.Equal(HttpStatusCode.OK, (await ActionAsync(admin, id, "post", ifMatch: "\"2\"")).StatusCode);
    }

    [Fact]
    public async Task Posting_twice_with_the_same_idempotency_key_replays_the_response_and_writes_one_set_of_movements()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var vaso = await CreateVariantAsync(admin, "Vaso idempotente", "IDE-1");
        await ReceiveAsync(admin, branch, vaso.Id, "6");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
        await OkBodyAsync(await PutLinesAsync(admin, id, "SET", ById(vaso.Id, "4")));
        await OkBodyAsync(await ActionAsync(admin, id, "submit"));

        var first = await ActionAsync(admin, id, "post", key: "0198aaaa-0000-7000-8000-000000000001");
        var second = await ActionAsync(admin, id, "post", key: "0198aaaa-0000-7000-8000-000000000001");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal(1, await MovementCountAsync(vaso.Id, "COUNT_ADJUST"));
        Assert.Equal(4m, await OnHandAsync(branch, vaso.Id));
    }

    [Fact]
    public async Task Lists_page_with_a_cursor_sort_and_filter_and_the_lines_of_a_count_page_too()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var variants = new List<TestVariant>();
        foreach (var name in new[] { "L1", "L2", "L3" })
        {
            var variant = await CreateVariantAsync(admin, "Pag " + name, "PAG-" + name);
            await ReceiveAsync(admin, branch, variant.Id, "5");
            variants.Add(variant);
        }

        var ids = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();
            ids.Add(id);
            if (index < 2)
            {
                await OkBodyAsync(await ActionAsync(admin, id, "cancel"));
            }
        }

        var page = await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&limit=2"));
        Assert.Equal(new[] { "CNT-000003", "CNT-000002" }, page["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
        var next = await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&limit=2&cursor={Uri.EscapeDataString(page["next_cursor"]!.GetValue<string>())}"));
        Assert.Equal(new[] { "CNT-000001" }, next["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
        Assert.Null(next["next_cursor"]);
        var ascending = await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&sort=number"));
        Assert.Equal("CNT-000001", ascending["data"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(2, (await OkBodyAsync(await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&status=cancelled")))["data"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&sort=bogus")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/v1/stock-counts?branch_id={branch}&cursor=garbage")).StatusCode);

        var open = ids[2];
        await OkBodyAsync(await PutLinesAsync(admin, open, "SET", ById(variants[0].Id, "5"), ById(variants[1].Id, "3")));
        var firstLines = await GetCountAsync(admin, open, "?limit=2");
        Assert.Equal(2, firstLines["lines"]!["data"]!.AsArray().Count);
        var secondLines = await GetCountAsync(admin, open, $"?limit=2&cursor={Uri.EscapeDataString(firstLines["lines"]!["next_cursor"]!.GetValue<string>())}");
        Assert.Single(secondLines["lines"]!["data"]!.AsArray());
        Assert.Null(secondLines["lines"]!["next_cursor"]);
        var reversed = await GetCountAsync(admin, open, "?sort=-line_no");
        Assert.Equal(new[] { 3, 2, 1 }, reversed["lines"]!["data"]!.AsArray().Select(node => node!["line_no"]!.GetValue<int>()));
        var differing = await GetCountAsync(admin, open, "?filter[difference]=true");
        Assert.Equal("PAG-L2", Assert.Single(differing["lines"]!["data"]!.AsArray())!["sku"]!.GetValue<string>());
        Assert.Equal(2, differing["lines_counted"]!.GetValue<int>());
        Assert.Equal(3, differing["lines_total"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/stock-counts/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Permissions_and_branch_rules_are_enforced()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var north = await CreateBranchAsync(admin, "NORTE");
        var reader = CreateAuthenticatedClient("inventory.read");
        var id = (await CreateCountAsync(admin, branch))["id"]!.GetValue<Guid>();

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(reader, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = branch, scope = "FULL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutLinesAsync(reader, id, "SET", ById(Guid.NewGuid(), "1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(reader, id, "submit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(reader, id, "post")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActionAsync(reader, id, "cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/v1/stock-counts/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAuthenticatedClient("sales.create").GetAsync($"/api/v1/stock-counts/{id}")).StatusCode);

        await DeactivateBranchAsync(admin, north);
        var inactive = await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = north, scope = "FULL" });
        Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode);
        Assert.Equal("BRANCH_INACTIVE", await CodeOf(inactive));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/v1/stock-counts", new { branch_id = Guid.NewGuid(), scope = "FULL" })).StatusCode);
    }
}
