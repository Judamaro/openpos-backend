// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>INV-03: low-stock alerts that fire on the crossing, re-arm, branch thresholds and reorder suggestions.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryAlertTests(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    private async Task<HttpResponseMessage> PatchThresholdAsync(HttpClient client, Guid branch, Guid variantId, string json, int? version = null)
    {
        // The stock level row is created (version 1) by the first thing that locks it, so a missing row reads as 1.
        var current = version ?? Math.Max(1, await ScalarAsync<int>("SELECT version FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v", ("b", branch), ("v", variantId)));
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/stock/{variantId}/threshold?branch_id={branch}")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{current}\"");
        return await client.SendAsync(request);
    }

    private async Task<JsonArray> AlertsAsync(HttpClient client, Guid branch, string? status = null) =>
        (await ReadAsync(await client.GetAsync($"/api/v1/stock-alerts?branch_id={branch}" + (status is null ? string.Empty : $"&status={status}"))))["data"]!.AsArray();

    [Fact]
    public async Task One_alert_and_one_event_per_crossing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Umbral", "UMB-1", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));

        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m))).IsSuccess); // 6 -> 4: crosses
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m))).IsSuccess); // 4 -> 3: already low

        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));
        Assert.Equal(1, (await OutboxCountAsync("stock.low")));
        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'stock.low'"))!)!;
        Assert.Equal(branch, payload["branch_id"]!.GetValue<Guid>());
        Assert.Equal(item.Id, payload["variant_id"]!.GetValue<Guid>());
        Assert.Equal("UMB-1", payload["sku"]!.GetValue<string>());
        Assert.Equal("4.000", payload["on_hand"]!.GetValue<string>());
        Assert.Equal("5.000", payload["threshold"]!.GetValue<string>());

        var alert = (await AlertsAsync(admin, branch, "ACTIVE")).Single()!;
        Assert.Equal("UMB-1", alert["sku"]!.GetValue<string>());
        Assert.Equal("4.000", alert["on_hand_at_trigger"]!.GetValue<string>());
        Assert.Equal("5.000", alert["threshold"]!.GetValue<string>());
    }

    [Fact]
    public async Task Rising_back_above_the_threshold_clears_the_alert_emits_replenished_and_re_arms()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Rearme", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 3m)); // 3: ACTIVE

        await ReceiveAsync(admin, branch, item.Id, "2"); // 5: still at the threshold
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(0, (await OutboxCountAsync("stock.replenished")));

        await ReceiveAsync(admin, branch, item.Id, "5"); // 10: above

        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal("CLEARED", (await ScalarAsync<string>("SELECT status FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));
        Assert.True((await ScalarAsync<bool>("SELECT cleared_at IS NOT NULL FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));
        Assert.Equal(1, (await OutboxCountAsync("stock.replenished")));

        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 6m)); // 4: crosses again

        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));
        Assert.Equal(2, (await OutboxCountAsync("stock.low")));
    }

    [Fact]
    public async Task An_adjustment_that_crosses_the_threshold_alerts_too()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Ajuste umbral", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "8");

        Assert.Equal(HttpStatusCode.Created, (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-4")])).StatusCode);

        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(1, (await OutboxCountAsync("stock.low")));
    }

    [Fact]
    public async Task A_missing_or_zero_threshold_disables_the_alert_and_a_zero_branch_override_does_too()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var none = await CreateVariantAsync(admin, "Sin umbral");
        var zero = await CreateVariantAsync(admin, "Umbral cero", threshold: "0");
        var overridden = await CreateVariantAsync(admin, "Anulado en sucursal", threshold: "5");
        foreach (var variant in new[] { none, zero, overridden })
        {
            await ReceiveAsync(admin, branch, variant.Id, "6");
        }

        Assert.Equal(HttpStatusCode.OK, (await PatchThresholdAsync(admin, branch, overridden.Id, "{\"low_stock_threshold\":0}")).StatusCode);
        foreach (var variant in new[] { none, zero, overridden })
        {
            await SellAsync(branch, Guid.NewGuid(), false, (variant.Id, 6m));
        }

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts")));
        Assert.Equal(0, (await OutboxCountAsync("stock.low")));
    }

    [Fact]
    public async Task The_branch_override_replaces_the_variant_threshold_and_null_restores_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Sobrescrito", "OVR-1", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "10");

        var patched = await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":2}");
        Assert.True(HttpStatusCode.OK == patched.StatusCode, await patched.Content.ReadAsStringAsync());
        var body = await ReadAsync(patched);
        Assert.Equal("2.000", body["threshold"]!.GetValue<string>());
        Assert.Equal("2.000", body["threshold_override"]!.GetValue<string>());

        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 6m)); // 4: above the override 2, below the variant's 5
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m)); // 2: at the override
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(2m, (await ScalarAsync<decimal>("SELECT threshold FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));

        var cleared = await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":null}");
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        var restored = await ReadAsync(cleared);
        Assert.Equal("5.000", restored["threshold"]!.GetValue<string>());
        Assert.Null(restored["threshold_override"]);
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id))); // still low against 5: the alert stays
    }

    [Fact]
    public async Task Changing_the_threshold_re_evaluates_the_alert()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Reevaluar");
        await ReceiveAsync(admin, branch, item.Id, "3");
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));

        Assert.Equal(HttpStatusCode.OK, (await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":5}")).StatusCode);
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(1, (await OutboxCountAsync("stock.low")));

        Assert.Equal(HttpStatusCode.OK, (await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":2}")).StatusCode);
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(1, (await OutboxCountAsync("stock.replenished")));

        Assert.Equal(HttpStatusCode.OK, (await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":4}")).StatusCode);
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(HttpStatusCode.OK, (await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":0}")).StatusCode);
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));
    }

    [Fact]
    public async Task The_threshold_endpoint_validates_permission_variant_and_body()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Validación");
        var service = await CreateVariantAsync(admin, "Servicio umbral", trackStock: false);
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await PatchThresholdAsync(cashier.Client, branch, item.Id, "{\"low_stock_threshold\":2}")).StatusCode);

        var untracked = await PatchThresholdAsync(admin, branch, service.Id, "{\"low_stock_threshold\":2}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, untracked.StatusCode);
        Assert.Equal("NOT_TRACKED", (await CodeOf(untracked)));
        Assert.Equal(HttpStatusCode.NotFound, (await PatchThresholdAsync(admin, branch, Guid.NewGuid(), "{\"low_stock_threshold\":2}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchThresholdAsync(admin, branch, item.Id, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PatchThresholdAsync(admin, branch, item.Id, "{\"low_stock_threshold\":-1}")).StatusCode);
    }

    [Fact]
    public async Task A_dismissed_alert_stays_quiet_until_the_stock_recovers_and_falls_again()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Descartar", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m));
        var id = (await AlertsAsync(admin, branch, "ACTIVE")).Single()!["id"]!.GetValue<Guid>();

        var dismissed = await admin.PostAsync($"/api/v1/stock-alerts/{id}/dismiss", null);

        Assert.True(HttpStatusCode.OK == dismissed.StatusCode, await dismissed.Content.ReadAsStringAsync());
        Assert.Equal("DISMISSED", (await ReadAsync(dismissed))["status"]!.GetValue<string>());
        Assert.Empty((await AlertsAsync(admin, branch, "ACTIVE")));
        Assert.Single((await AlertsAsync(admin, branch, "DISMISSED")));

        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m)); // still low: no new alert
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts")));

        await ReceiveAsync(admin, branch, item.Id, "10"); // 13: no ACTIVE alert, so nothing to clear
        Assert.Equal(0, (await OutboxCountAsync("stock.replenished")));
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 9m)); // 4: crosses again
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/v1/stock-alerts/{id}/dismiss", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/stock-alerts/{Guid.NewGuid()}/dismiss", null)).StatusCode);
    }

    [Fact]
    public async Task Alerts_can_be_listed_by_status_and_branch_by_anyone_with_inventory_read()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Listado", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m));
        var cashier = await CreateCashierClientAsync();

        Assert.Single((await ReadAsync(await cashier.Client.GetAsync("/api/v1/stock-alerts?status=ACTIVE")))["data"]!.AsArray()); // branch of the token
        Assert.Empty((await AlertsAsync(admin, branch, "CLEARED")));
        Assert.Empty((await ReadAsync(await admin.GetAsync($"/api/v1/stock-alerts?branch_id={Guid.NewGuid()}")))["data"]!.AsArray());
    }

    [Fact]
    public async Task Alert_creation_is_unique_under_concurrency_a_single_active_alert_and_a_single_low_event()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Alerta concurrente", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m))));

        Assert.True(results.All(outcome => outcome.IsSuccess));
        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(1, (await ActiveAlertCountAsync(item.Id)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_alerts WHERE variant_id = @v", ("v", item.Id))));
        Assert.Equal(1, (await OutboxCountAsync("stock.low")));
    }

    [Fact]
    public async Task The_database_itself_refuses_a_second_active_alert_for_the_same_variant_and_branch()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Índice", threshold: "5");
        await ReceiveAsync(admin, branch, item.Id, "6");
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m));

        var duplicate = async () => await ExecuteSqlAsync(
            "INSERT INTO inventory.stock_alerts (id, branch_id, variant_id, threshold, on_hand_at_trigger, status, triggered_at, created_at, updated_at) VALUES (@id, @b, @v, 5, 1, 'ACTIVE', now(), now(), now())",
            ("id", Guid.NewGuid()),
            ("b", branch),
            ("v", item.Id));

        await Assert.ThrowsAsync<Npgsql.PostgresException>(duplicate);
    }

    // ---- reorder suggestions ----

    [Fact]
    public async Task Reorder_suggestions_list_variants_at_or_below_the_threshold_with_the_thirty_day_sales_pace()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var busy = await CreateVariantAsync(admin, "Se vende mucho", "REO-A", threshold: "10");
        var quiet = await CreateVariantAsync(admin, "Casi no se vende", "REO-C", threshold: "10");
        var healthy = await CreateVariantAsync(admin, "Con stock", "REO-B", threshold: "10");
        await ReceiveAsync(admin, branch, busy.Id, "30");
        await ReceiveAsync(admin, branch, quiet.Id, "4");
        await ReceiveAsync(admin, branch, healthy.Id, "50");

        var oldSale = Guid.NewGuid();
        await SellAsync(branch, oldSale, false, (busy.Id, 4m));
        await ExecuteSqlAsync("UPDATE inventory.stock_movements SET created_at = now() - interval '40 days' WHERE source_id = @s", ("s", oldSale)); // outside the window
        var voided = Guid.NewGuid();
        await SellAsync(branch, voided, false, (busy.Id, 5m));
        await WithLedgerAsync(ledger => ledger.ReverseSaleAsync(voided)); // nets to zero
        await SellAsync(branch, Guid.NewGuid(), false, (busy.Id, 10m));
        await SellAsync(branch, Guid.NewGuid(), false, (busy.Id, 5m));
        Assert.Equal(11m, (await OnHandAsync(branch, busy.Id))); // 30 - 4 (old) - 10 - 5
        await SellAsync(branch, Guid.NewGuid(), false, (busy.Id, 10m)); // on_hand 1; sales of the last 30 days: 10 + 5 + 10 (the voided 5 nets to zero)

        var response = await admin.GetAsync($"/api/v1/stock/reorder-suggestions?branch_id={branch}");

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var data = (await ReadAsync(response))["data"]!.AsArray();
        Assert.Equal(new[] { "REO-A", "REO-C" }, data.Select(node => node!["sku"]!.GetValue<string>())); // by days of cover; REO-C has no sales: last
        var a = data[0]!;
        Assert.Equal("1.000", a["on_hand"]!.GetValue<string>());
        Assert.Equal("10.000", a["threshold"]!.GetValue<string>());
        Assert.Equal("0.833", a["avg_daily_sales"]!.GetValue<string>()); // 25 units in 30 days
        Assert.Equal("1.200", a["days_of_cover"]!.GetValue<string>());
        Assert.Equal("24.000", a["suggested_quantity"]!.GetValue<string>()); // another 30 days at that pace (25 units) minus what is on hand
        var c = data[1]!;
        Assert.Equal("0.000", c["avg_daily_sales"]!.GetValue<string>());
        Assert.Null(c["days_of_cover"]);
        Assert.Equal("0.000", c["suggested_quantity"]!.GetValue<string>());
    }
}
