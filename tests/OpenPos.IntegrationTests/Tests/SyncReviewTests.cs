// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The review of the offline sync block: rejections that cannot be recorded, alias chains, archived customers, merge races, the lock and the gate of the push, PAN checks, the watermark of the pull and the facts rebuild lock.</summary>
public sealed class SyncReviewTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    private static readonly Guid ConsumidorFinal = Guid.Parse("01930000-0000-7000-8000-00000000c001");

    private async Task<Guid> NewCustomerAsync(Rig rig, string name, string? document = null, string? phone = null)
    {
        var response = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = name, document_type = document is null ? null : "CC", document_number = document, phone }, Json);
        return IdOf(await OkAsync(response, HttpStatusCode.Created));
    }

    private async Task<HttpResponseMessage> ResolveAsync(HttpClient client, Guid id, object body)
    {
        var tag = (await client.GetAsync($"/api/v1/sync/conflicts/{id}")).Headers.ETag?.Tag;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sync/conflicts/{id}/resolve") { Content = JsonContent.Create(body, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await client.SendAsync(request);
    }

    /// <summary>An existing customer with a phone, and a customer created offline that shares it (with a document): the CUSTOMER_DUPLICATE conflict.</summary>
    private async Task<(Guid Existing, Guid Offline, string Document, Guid ConflictId)> DuplicateAsync(Rig rig, string phone = "+573001112233")
    {
        var existing = await NewCustomerAsync(rig, "Dueña del teléfono", phone: phone);
        var offline = Guid.NewGuid();
        var document = "9" + Random.Shared.Next(100000, 999999);
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "customer.created_offline", new { customer = new { id = offline, name = "Duplicada", phone, document_type = "CC", document_number = document } }));
        Assert.Equal("CONFLICT", StatusOf(response, 0));
        return (existing, offline, document, response["results"]![0]!["conflict_id"]!.GetValue<Guid>());
    }

    private Task AliasAsync(Guid clientId, Guid serverId) =>
        ExecuteSqlAsync(
            "INSERT INTO sync.sync_id_aliases (entity_type, client_id, server_id, created_at, updated_at, version) VALUES ('customer', @c, @s, now(), now(), 1)",
            ("c", clientId),
            ("s", serverId));

    private static JsonNode DocOf(object doc) => JsonSerializer.SerializeToNode(doc, Json)!;

    // ----- A: a rejection that cannot be recorded is retryable ----------------------------------------------------------------

    [Fact]
    public async Task A_rejection_that_cannot_be_recorded_is_answered_as_a_retryable_failure_and_is_recorded_once_the_store_works()
    {
        var rig = await NewRigAsync();
        var opId = OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1));
        var operation = Op(opId, "inventory.count_offline", new { });
        await ExecuteSqlAsync("CREATE FUNCTION sync.fail_rejection() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected fault'; END $$");
        await ExecuteSqlAsync("CREATE TRIGGER fail_rejection BEFORE INSERT ON sync.sync_operations FOR EACH ROW WHEN (NEW.status = 'REJECTED') EXECUTE FUNCTION sync.fail_rejection()");

        JsonNode failed;
        try
        {
            failed = await PushAsync(rig, operation);
        }
        finally
        {
            await ExecuteSqlAsync("DROP TRIGGER fail_rejection ON sync.sync_operations");
            await ExecuteSqlAsync("DROP FUNCTION sync.fail_rejection()");
        }

        Assert.Equal("OPERATION_FAILED", ErrorCodeOf(failed, 0));
        Assert.Equal(0, await CountAsync("sync.sync_operations"));
        var retried = await PushAsync(rig, operation);
        Assert.Equal("UNKNOWN_OPERATION", ErrorCodeOf(retried, 0));
        Assert.Equal("DUPLICATE", StatusOf(await PushAsync(rig, operation), 0));
    }

    // ----- B: aliases end at the customer that stays --------------------------------------------------------------------------

    [Fact]
    public async Task A_chain_of_aliases_leads_a_sale_to_the_final_customer()
    {
        var rig = await NewRigAsync();
        var final = await NewCustomerAsync(rig, "Final");
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await AliasAsync(first, second);
        await AliasAsync(second, final);
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "OFF-A-1", saleId: saleId, customerId: first));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(final, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
    }

    [Fact]
    public async Task A_cycle_of_aliases_does_not_loop_and_leaves_the_sale_with_a_customer_missing_conflict()
    {
        var rig = await NewRigAsync();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await AliasAsync(first, second);
        await AliasAsync(second, first);

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "OFF-A-2", customerId: first));

        Assert.Equal("CONFLICT", StatusOf(response, 0));
    }

    [Fact]
    public async Task A_merge_points_the_aliases_that_ended_at_the_duplicate_to_the_customer_that_stays_and_the_archived_duplicate_no_longer_claims_its_document()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, document, conflict) = await DuplicateAsync(rig);
        var earlier = Guid.NewGuid();
        await AliasAsync(earlier, offline);

        var merged = await ResolveAsync(admin, conflict, new { resolution = "MERGE", note = "misma persona" });
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);

        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", earlier)));
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", offline)));
        var again = Guid.NewGuid();
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "customer.created_offline", new { customer = new { id = again, name = "Otra vez", document_type = "CC", document_number = document } }));
        Assert.Equal("APPLIED", StatusOf(response, 0));

        // The archived duplicate cleared its document with the merge, so a new customer that brings it is created, not redirected to the survivor.
        Assert.Equal(again, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_id_aliases WHERE client_id = @c", ("c", again)));
    }

    // ----- D: the late sync keeps the cash row of the closing -----------------------------------------------------------------

    [Fact]
    public async Task A_late_sale_rewrites_the_cash_row_the_session_was_closed_with_even_if_another_cash_method_is_the_default_now()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "cash-eur", name = "Efectivo EUR", kind = "CASH" });
        await ExecuteSqlAsync("UPDATE cash.payment_methods SET sort_order = 99 WHERE id = @id", ("id", PaymentMethodIds.Cash));
        await ExecuteSqlAsync("UPDATE cash.payment_methods SET sort_order = -1 WHERE code = 'cash-eur'");

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "OFF-D-1"));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(1, await CountAsync("cash.cash_session_method_totals", $"session_id = '{rig.SessionId}'"));
        Assert.Equal(103500m, await ScalarAsync<decimal>("SELECT expected_amount FROM cash.cash_session_method_totals WHERE payment_method_id = @m", ("m", PaymentMethodIds.Cash)));
        Assert.Equal(100000m, await ScalarAsync<decimal>("SELECT counted_amount FROM cash.cash_session_method_totals WHERE payment_method_id = @m", ("m", PaymentMethodIds.Cash)));
        Assert.Equal(-3500m, await ScalarAsync<decimal>("SELECT difference FROM cash.cash_session_method_totals WHERE payment_method_id = @m", ("m", PaymentMethodIds.Cash)));
    }

    // ----- F: the cash rounding of an offline sale ----------------------------------------------------------------------------

    [Fact]
    public async Task An_offline_cash_sale_charged_under_other_rounding_settings_is_applied_with_a_totals_mismatch()
    {
        var rig = await NewRigAsync();
        await ExecuteSqlAsync("UPDATE organization.business_settings SET cash_rounding_increment = 100");
        JsonNode Sale(string adjustment, decimal paid, string ticket)
        {
            var doc = DocOf(SaleDoc(rig, Guid.NewGuid(), ticket, [SaleLine(rig.Product, 3550m, 1m)], 3550m));
            doc["sale"]!["totals"]!["rounding_adjustment"] = adjustment;
            doc["sale"]!["payments"]![0]!["amount"] = M(paid);
            doc["sale"]!["payments"]![0]!["tendered"] = M(paid);
            return doc;
        }

        var response = await PushAsync(
            rig,
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "sale.completed_offline", Sale(M(0), 3550m, "OFF-F-1")),
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "sale.completed_offline", Sale(M(50), 3600m, "OFF-F-2")),
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", Sale(M(50), 3550m, "OFF-F-3")));

        // Charged under other settings (no rounding where the rule now gives 50): applied as charged, with one conflict that carries the expected adjustment.
        Assert.Equal("CONFLICT", StatusOf(response, 0));
        var conflictId = response["results"]![0]!["conflict_id"]!.GetValue<Guid>();
        Assert.Equal("TOTALS_MISMATCH", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Equal("50.0000", await ScalarAsync<string>("SELECT server_version->>'rounding_adjustment' FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 2));
        Assert.Equal(2, await SalesCountAsync());
    }

    // ----- G / H: coupons ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_offline_sale_takes_the_coupon_lock_before_it_waits_for_the_stock()
    {
        var rig = await NewRigAsync();
        var tracked = await TrackedProductAsync("Rastreado", "10000.0000", "50");
        var coupon = await CreateCouponAsync(tracked.Admin, "ORDEN", "AMOUNT", "1000");
        var couponId = IdOf(coupon);
        var doc = DocOf(SaleDoc(
            rig,
            Guid.NewGuid(),
            "OFF-G-1",
            [new { id = Guid.NewGuid(), variant_id = tracked.Product.VariantId, quantity = "1.000", unit_price = M(10000), gross_amount = M(10000), discount_amount = M(0), document_discount_share = M(1000), net_amount = M(9000), tax_amount = M(0), total = M(9000), taxes = Array.Empty<object>() }],
            9000m,
            couponCode: "ORDEN",
            documentDiscount: new { type = "AMOUNT", value = M(1000) },
            subtotal: 9000m,
            discount: 1000m));

        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var holdingStock = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT 1 FROM inventory.stock_levels WHERE variant_id = @v FOR UPDATE", holder, holdingStock))
        {
            hold.Parameters.AddWithValue("v", tracked.Product.VariantId);
            await hold.ExecuteScalarAsync();
        }

        var push = Task.Run(() => PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", doc)));
        var couponLocked = false;
        for (var attempt = 0; attempt < 50 && !couponLocked; attempt++)
        {
            await Task.Delay(100);
            await using var probe = new NpgsqlConnection(Fixture.ConnectionString);
            await probe.OpenAsync();
            await using var probing = await probe.BeginTransactionAsync();
            try
            {
                await using var command = new NpgsqlCommand("SELECT 1 FROM sales.coupons WHERE id = @id FOR UPDATE NOWAIT", probe, probing);
                command.Parameters.AddWithValue("id", couponId);
                await command.ExecuteScalarAsync();
            }
            catch (PostgresException exception) when (exception.SqlState == "55P03")
            {
                couponLocked = true;
            }
        }

        Assert.False(push.IsCompleted);
        await holdingStock.RollbackAsync();
        var response = await push;

        Assert.True(couponLocked, "the coupon row was not locked while the sale waited for the stock");
        Assert.Equal("APPLIED", StatusOf(response, 0));
    }

    [Fact]
    public async Task A_coupon_that_is_expired_and_also_used_up_still_reports_the_overuse()
    {
        var rig = await NewRigAsync("10000.0000");
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "VENCIDO", "AMOUNT", "1000", new { max_uses = 1 });
        await ExecuteSqlAsync("UPDATE sales.coupons SET valid_from = now() - interval '3 days', valid_to = now() - interval '1 day'");
        var start = DateTimeOffset.UtcNow.AddMinutes(-4);
        object Discounted(string ticket) => SaleDoc(
            rig,
            Guid.NewGuid(),
            ticket,
            [new { id = Guid.NewGuid(), variant_id = rig.Product.VariantId, quantity = "1.000", unit_price = M(10000), gross_amount = M(10000), discount_amount = M(0), document_discount_share = M(1000), net_amount = M(9000), tax_amount = M(0), total = M(9000), taxes = Array.Empty<object>() }],
            9000m,
            couponCode: "VENCIDO",
            documentDiscount: new { type = "AMOUNT", value = M(1000) },
            subtotal: 9000m,
            discount: 1000m);

        var response = await PushAsync(rig, Op(OpIdAt(start), "sale.completed_offline", Discounted("OFF-H-1")), Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", Discounted("OFF-H-2")));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal("CONFLICT", StatusOf(response, 1));
        Assert.Equal("COUPON_OVERUSE", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE id = @id", ("id", response["results"]![1]!["conflict_id"]!.GetValue<Guid>())));
        Assert.Equal(2, await CountAsync("sales.coupon_redemptions", "released_at IS NULL"));
    }

    // ----- I: card numbers ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_card_number_in_an_offline_document_is_rejected_without_writes_and_without_echoing_it_while_ordinary_notes_pass()
    {
        var rig = await NewRigAsync();
        const string pan = "4111 1111 1111 1111";
        JsonNode Sale(string ticket, string note)
        {
            var doc = DocOf(SaleDoc(rig, Guid.NewGuid(), ticket, [SaleLine(rig.Product, 3500m, 1m)], 3500m));
            doc["sale"]!["note"] = note;
            return doc;
        }

        var start = DateTimeOffset.UtcNow.AddMinutes(-4);
        var response = await PushAsync(
            rig,
            Op(OpIdAt(start), "sale.completed_offline", Sale("OFF-I-1", "pagó con " + pan)),
            Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", Sale("OFF-I-2", "cliente pidió factura 2024")),
            Op(OpIdAt(start.AddSeconds(2)), "customer.created_offline", new { customer = new { id = Guid.NewGuid(), name = "Tarjeta " + pan } }),
            Op(OpIdAt(start.AddSeconds(3)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_IN", amount = M(1000), reason = "FLOAT_IN", note = pan } }));

        Assert.Equal("SENSITIVE_DATA_REJECTED", ErrorCodeOf(response, 0));
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal("SENSITIVE_DATA_REJECTED", ErrorCodeOf(response, 2));
        Assert.Equal("SENSITIVE_DATA_REJECTED", ErrorCodeOf(response, 3));
        Assert.DoesNotContain("1111 1111", response.ToJsonString());
        Assert.Equal(1, await SalesCountAsync());
        Assert.Equal(0, await CountAsync("customers.customers", "full_name LIKE 'Tarjeta%'"));
        Assert.Equal(0, await CountAsync("cash.cash_movements", "NOT is_automatic"));
        Assert.Equal(0, await CountAsync("sync.sync_operations", "result::text LIKE '%1111 1111%'"));
    }

    // ----- J: the watermark of the pull ---------------------------------------------------------------------------------------

    [Fact]
    public async Task The_customer_feed_and_the_catalog_snapshot_leave_out_what_changed_after_the_watermark()
    {
        var rig = await NewRigAsync();
        await NewCustomerAsync(rig, "Reciente");
        var before = DateTimeOffset.UtcNow.AddMinutes(-10);
        var after = DateTimeOffset.UtcNow.AddMinutes(10);

        var (inLag, upToNow, everything, snapshotLag, snapshotNow) = await WithScopeAsync2(async sp =>
        {
            var feed = sp.GetRequiredService<ICustomerChangeFeed>();
            var catalog = sp.GetRequiredService<ICatalogSnapshotReader>();
            return (
                await feed.ListChangedAsync(null, null, 100, before),
                await feed.ListChangedAsync(null, null, 100, after),
                await feed.ListChangedAsync(null, null, 100, null),
                (await catalog.GetPageAsync(null, 100, before)).Value,
                (await catalog.GetPageAsync(null, 100, after)).Value);
        });

        Assert.DoesNotContain(inLag.Customers, customer => customer.FullName == "Reciente");
        Assert.Contains(upToNow.Customers, customer => customer.FullName == "Reciente");
        Assert.Contains(everything.Customers, customer => customer.FullName == "Reciente");
        Assert.Empty(snapshotLag.Changed);
        Assert.NotEmpty(snapshotNow.Changed);
    }

    private async Task<T> WithScopeAsync2<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    // ----- M: the lock and the gate of the push ------------------------------------------------------------------------------

    [Fact]
    public async Task A_push_whose_terminal_lock_stays_held_answers_503_sync_busy_with_retry_after_and_then_works_once_released()
    {
        var rig = await NewRigAsync();
        var operation = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "OFF-M-1");
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@key, 0))", holder))
        {
            hold.Parameters.AddWithValue("key", $"sync:push:{rig.TerminalId:D}");
            await hold.ExecuteScalarAsync();
        }

        var busy = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { terminal_id = rig.TerminalId, operations = new[] { operation } });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
        Assert.Equal("SYNC_BUSY", await CodeOf(busy));
        Assert.True(busy.Headers.Contains("Retry-After"));
        Assert.Equal(0, await SalesCountAsync());
        await using (var release = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtextextended(@key, 0))", holder))
        {
            release.Parameters.AddWithValue("key", $"sync:push:{rig.TerminalId:D}");
            await release.ExecuteScalarAsync();
        }

        Assert.Equal("APPLIED", StatusOf(await PushAsync(rig, operation), 0));
    }

    // ----- N: an op_id of another terminal -----------------------------------------------------------------------------------

    [Fact]
    public async Task An_op_id_already_used_by_another_terminal_is_rejected_without_the_stored_result_and_the_owner_still_replays()
    {
        var owner = await NewRigAsync();
        var (secondTerminal, secondToken) = await PairTerminalAsync(await CreateAdminClientAsync(), owner.Cashier.RegisterId);
        var other = owner with { Cashier = owner.Cashier with { TerminalId = secondTerminal, DeviceToken = secondToken } };
        var opId = OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1));
        var first = await PushAsync(owner, SimpleSaleOp(owner, opId, "OFF-N-1"));
        var documentId = first["results"]![0]!["document_id"]!.GetValue<Guid>();

        var stolen = await PushAsync(other, SimpleSaleOp(other, opId, "OFF-N-2"));
        var replay = await PushAsync(owner, SimpleSaleOp(owner, opId, "OFF-N-1"));

        Assert.Equal("REJECTED", StatusOf(stolen, 0));
        Assert.Equal("OP_ID_CONFLICT", ErrorCodeOf(stolen, 0));
        Assert.Null(stolen["results"]![0]!["document_id"]);
        Assert.DoesNotContain(documentId.ToString(), stolen.ToJsonString());
        Assert.Equal("DUPLICATE", StatusOf(replay, 0));
        Assert.Equal(documentId, replay["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal(owner.TerminalId, await ScalarAsync<Guid>("SELECT terminal_id FROM sync.sync_operations WHERE op_id = @id", ("id", opId)));
        Assert.Equal(1, await SalesCountAsync());
    }

    // ----- Q: archived customers ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_archived_customer_cannot_be_given_to_an_online_sale()
    {
        var rig = await NewRigAsync();
        var customer = await NewCustomerAsync(rig, "Fusionado");
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ARCHIVED' WHERE id = @id", ("id", customer));

        var response = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/sales", new { customer_id = customer }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(response));
    }

    [Fact]
    public async Task A_draft_whose_customer_was_archived_meanwhile_cannot_be_completed()
    {
        var rig = await NewRigAsync();
        var customer = await NewCustomerAsync(rig, "Fusionado después");
        var sale = await SaleForAsync(rig.Cashier.Client, rig.Product, customer);
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ARCHIVED' WHERE id = @id", ("id", customer));

        var response = await TryCompleteAsync(rig.Cashier.Client, sale, [CardPayment(sale["total"]!.GetValue<string>())]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(response));
        Assert.Equal("DRAFT", await ScalarAsync<string>("SELECT status FROM sales.sales WHERE id = @id", ("id", IdOf(sale))));
    }

    // ----- R: merge against a push in flight -----------------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_for_a_customer_being_merged_waits_for_the_merge_and_lands_on_the_survivor()
    {
        var rig = await NewRigAsync();
        var existing = await NewCustomerAsync(rig, "Sobreviviente");
        var duplicate = await NewCustomerAsync(rig, "Duplicado");
        var saleId = Guid.NewGuid();
        await using var merger = new NpgsqlConnection(Fixture.ConnectionString);
        await merger.OpenAsync();
        await using var merging = await merger.BeginTransactionAsync();
        await using (var lockRow = new NpgsqlCommand("SELECT 1 FROM customers.customers WHERE id = @id FOR UPDATE", merger, merging))
        {
            lockRow.Parameters.AddWithValue("id", duplicate);
            await lockRow.ExecuteScalarAsync();
        }

        var push = Task.Run(() => PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-R-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m, customerId: duplicate))));
        await Task.Delay(1500);
        var waited = !push.IsCompleted;
        await using (var archive = new NpgsqlCommand(
            "UPDATE customers.customers SET status = 'ARCHIVED' WHERE id = @id; INSERT INTO sync.sync_id_aliases (entity_type, client_id, server_id, created_at, updated_at, version) VALUES ('customer', @id, @survivor, now(), now(), 1)",
            merger,
            merging))
        {
            archive.Parameters.AddWithValue("id", duplicate);
            archive.Parameters.AddWithValue("survivor", existing);
            await archive.ExecuteNonQueryAsync();
        }

        await merging.CommitAsync();
        var response = await push;

        Assert.True(waited, "the sale did not wait for the merge that holds the customer");
        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
    }

    [Fact]
    public async Task A_merge_waits_for_a_sale_in_flight_for_the_duplicate_and_moves_it()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, _, conflict) = await DuplicateAsync(rig);
        var saleId = Guid.NewGuid();
        await using var seller = new NpgsqlConnection(Fixture.ConnectionString);
        await seller.OpenAsync();
        await using var selling = await seller.BeginTransactionAsync();
        await using (var share = new NpgsqlCommand("SELECT 1 FROM customers.customers WHERE id = @id FOR KEY SHARE", seller, selling))
        {
            share.Parameters.AddWithValue("id", offline);
            await share.ExecuteScalarAsync();
        }

        var merge = Task.Run(() => ResolveAsync(admin, conflict, new { resolution = "MERGE", note = "misma persona" }));
        await Task.Delay(1500);
        var waited = !merge.IsCompleted;
        await selling.CommitAsync();
        var response = await merge;

        Assert.True(waited, "the merge did not wait for the sale that holds the customer");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", offline)));
    }

    // ----- S: store credit blocks the merge ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_merge_is_refused_when_the_duplicate_has_any_store_credit_entry_even_one_that_nets_to_zero()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offline, _, conflict) = await DuplicateAsync(rig);
        foreach (var (type, balance) in new[] { ("ADJUSTMENT", 1000m), ("PAYMENT", 0m) })
        {
            await ExecuteSqlAsync(
                $"INSERT INTO customers.customer_credit_entries (id, customer_id, type, amount, balance_after, created_at, updated_at) VALUES (@id, @c, '{type}', 1000, @b, now(), now())",
                ("id", Guid.NewGuid()),
                ("c", offline),
                ("b", balance));
        }

        var response = await ResolveAsync(admin, conflict, new { resolution = "MERGE", note = "x" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("MERGE_NOT_ALLOWED", await CodeOf(response));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
    }

    // ----- U: facts rebuild against the projector ----------------------------------------------------------------------------

    [Fact]
    public async Task The_facts_rebuild_waits_for_a_projector_that_holds_a_day_and_the_projector_waits_for_a_rebuild_that_holds_it()
    {
        await CompleteSetupAsync();
        var day = new DateOnly(2026, 11, 20);

        // A projector in flight (shared lock of the day): the rebuild waits for it.
        await using var projector = new NpgsqlConnection(Fixture.ConnectionString);
        await projector.OpenAsync();
        await using var projecting = await projector.BeginTransactionAsync();
        foreach (var key in new[] { "reporting:facts:all", FactsStore.DayKey(day) })
        {
            await using var share = new NpgsqlCommand("SELECT pg_advisory_xact_lock_shared(hashtextextended(@key, 0))", projector, projecting);
            share.Parameters.AddWithValue("key", key);
            await share.ExecuteScalarAsync();
        }

        var rebuild = Task.Run(() => WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var result = await sp.GetRequiredService<FactsRebuilder>().VerifyAsync(day, day, repair: true);
            await transaction.CommitAsync();
            Assert.True(result.IsSuccess);
        }));
        await Task.Delay(1500);
        var rebuildWaited = !rebuild.IsCompleted;
        await projecting.CommitAsync();
        await rebuild;
        Assert.True(rebuildWaited, "the rebuild did not wait for the projector that holds the day");

        // A rebuild in flight (exclusive lock of the day): the projector waits for it.
        var release = new TaskCompletionSource();
        var locked = new TaskCompletionSource();
        var holding = Task.Run(() => WithScopeAsync(async sp =>
        {
            try
            {
                await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
                await sp.GetRequiredService<FactsRebuilder>().VerifyAsync(day, day, repair: true);
                locked.SetResult();
                await release.Task;
                await transaction.CommitAsync();
            }
            catch (Exception exception)
            {
                // A failure before the lock is held must reach the test instead of leaving it waiting.
                locked.TrySetException(exception);
                throw;
            }
        }));
        var projectionWaited = false;
        try
        {
            await locked.Task;
            var projection = Task.Run(() => WithScopeAsync(async sp =>
            {
                await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
                var facts = new FactSet(
                    [new SalesDailyFact { Date = day, BranchId = Guid.NewGuid(), RegisterId = Guid.NewGuid(), CashierId = Guid.NewGuid(), VariantId = Guid.NewGuid(), CategoryId = Guid.NewGuid() }],
                    []);
                await sp.GetRequiredService<IFactsStore>().AddSaleAsync(Guid.NewGuid(), facts, CancellationToken.None);
                await transaction.CommitAsync();
            }));
            await Task.Delay(1500);
            projectionWaited = !projection.IsCompleted;
            release.TrySetResult();
            await holding;
            await projection;
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.True(projectionWaited, "the projector did not wait for the rebuild that holds the day");
    }

    // ----- second review ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_late_sale_rewrites_the_cash_method_recorded_at_closing_even_when_another_cash_method_with_a_stored_total_sorts_first()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        Assert.Equal(PaymentMethodIds.Cash, await ScalarAsync<Guid>("SELECT closing_cash_method_id FROM cash.cash_sessions WHERE id = @id", ("id", rig.SessionId)));
        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "cash-gbp", name = "Efectivo GBP", kind = "CASH" });
        await ExecuteSqlAsync("UPDATE cash.payment_methods SET sort_order = -1 WHERE code = 'cash-gbp'");
        await ExecuteSqlAsync(
            "INSERT INTO cash.cash_session_method_totals (session_id, payment_method_id, expected_amount, counted_amount, difference) SELECT @s, id, 0, 0, 0 FROM cash.payment_methods WHERE code = 'cash-gbp'",
            ("s", rig.SessionId));

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "OFF-2D-1"));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(103500m, await ScalarAsync<decimal>("SELECT expected_amount FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", rig.SessionId), ("m", PaymentMethodIds.Cash)));
        Assert.Equal(0m, await ScalarAsync<decimal>("SELECT expected_amount FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id <> @m", ("s", rig.SessionId), ("m", PaymentMethodIds.Cash)));
    }

    // ----- ADR 0017 section 14: sessions closed before closing_cash_method_id ------------------------------------------------------

    private async Task<Guid> AddSecondCashMethodTotalAsync(Guid sessionId)
    {
        var admin = await CreateAdminClientAsync();
        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "cash-gbp", name = "Efectivo GBP", kind = "CASH" });
        var id = await ScalarAsync<Guid>("SELECT id FROM cash.payment_methods WHERE code = 'cash-gbp'");
        await ExecuteSqlAsync(
            "INSERT INTO cash.cash_session_method_totals (session_id, payment_method_id, expected_amount, counted_amount, difference) VALUES (@s, @m, 7, 5, -2)",
            ("s", sessionId),
            ("m", id));
        return id;
    }

    private async Task AssertUnreconciledAsync(Rig rig, Guid[] candidates, string documentType)
    {
        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "OFF-14-1"));
        Assert.Equal("APPLIED", StatusOf(response, 0));
        var session = await GetSessionAsync(await CreateAdminClientAsync(), rig.SessionId);
        Assert.Equal(103500m, Dec(session["expected_cash"]));
        Assert.Equal(-3500m, Dec(session["cash_difference"]));
        Assert.Equal(1, await AuditCountAsync("cash.session.late_sync"));
        Assert.Equal("false", await ScalarAsync<string>("SELECT after->>'method_totals_rewritten' FROM platform.audit_log WHERE action = 'cash.session.late_sync'"));
        var json = JsonNode.Parse(await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'cash.session.late_sync_unreconciled' AND entity_id = @id", ("id", rig.SessionId.ToString())) ?? throw new InvalidOperationException("no audit entry"))!;
        Assert.Equal(rig.SessionId, json["session_id"]!.GetValue<Guid>());
        Assert.Equal(documentType, json["document_type"]!.GetValue<string>());
        Assert.Equal(candidates.Order().ToArray(), json["candidate_cash_method_ids"]!.AsArray().Select(node => node!.GetValue<Guid>()).Order().ToArray());
        Assert.NotEqual(Guid.Empty, json["document_id"]!.GetValue<Guid>());
        Assert.NotEqual(Guid.Empty, json["branch_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task The_backfill_fills_a_legacy_closed_session_with_one_cash_total_and_a_late_sale_then_rewrites_that_row()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));

        await ExecuteSqlAsync(ClosingCashMethodBackfill.Sql);
        await ExecuteSqlAsync(ClosingCashMethodBackfill.Sql);

        Assert.Equal(PaymentMethodIds.Cash, await ScalarAsync<Guid>("SELECT closing_cash_method_id FROM cash.cash_sessions WHERE id = @id", ("id", rig.SessionId)));
        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "OFF-14-0"));
        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(103500m, await ScalarAsync<decimal>("SELECT expected_amount FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", rig.SessionId), ("m", PaymentMethodIds.Cash)));
        Assert.Equal("true", await ScalarAsync<string>("SELECT after->>'method_totals_rewritten' FROM platform.audit_log WHERE action = 'cash.session.late_sync'"));
        Assert.Equal(0, await AuditCountAsync("cash.session.late_sync_unreconciled"));
    }

    [Fact]
    public async Task The_backfill_leaves_a_legacy_session_with_two_cash_totals_untouched()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await AddSecondCashMethodTotalAsync(rig.SessionId);
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));

        await ExecuteSqlAsync(ClosingCashMethodBackfill.Sql);

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE closing_cash_method_id IS NOT NULL"));
    }

    [Fact]
    public async Task The_backfill_leaves_a_legacy_session_without_totals_and_an_open_session_untouched()
    {
        var rig = await NewRigAsync();
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE closing_cash_method_id IS NOT NULL"));
        await ExecuteSqlAsync(ClosingCashMethodBackfill.Sql);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE closing_cash_method_id IS NOT NULL"));

        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await ExecuteSqlAsync("DELETE FROM cash.cash_session_method_totals WHERE session_id = @id", ("id", rig.SessionId));
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));
        await ExecuteSqlAsync(ClosingCashMethodBackfill.Sql);

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE closing_cash_method_id IS NOT NULL"));
    }

    [Fact]
    public async Task A_late_sale_on_a_legacy_session_with_two_cash_totals_recomputes_the_cash_but_leaves_every_total_and_audits_the_candidates()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        var second = await AddSecondCashMethodTotalAsync(rig.SessionId);
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));
        var before = await ScalarAsync<string>("SELECT string_agg(payment_method_id || ':' || expected_amount || ':' || counted_amount || ':' || difference, ',' ORDER BY payment_method_id) FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", rig.SessionId));

        await AssertUnreconciledAsync(rig, [PaymentMethodIds.Cash, second], "SALE");

        Assert.Equal(before, await ScalarAsync<string>("SELECT string_agg(payment_method_id || ':' || expected_amount || ':' || counted_amount || ':' || difference, ',' ORDER BY payment_method_id) FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", rig.SessionId)));
        Assert.Equal(1, await OutboxCountAsync("cash.session_late_synced"));
    }

    [Fact]
    public async Task A_late_sale_on_a_legacy_session_without_totals_recomputes_the_cash_and_audits_it_as_unreconciled_with_no_candidates()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await ExecuteSqlAsync("DELETE FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", rig.SessionId));
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));

        await AssertUnreconciledAsync(rig, [], "SALE");

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", rig.SessionId)));
    }

    [Fact]
    public async Task A_late_movement_on_a_legacy_session_is_applied_and_audited_as_unreconciled_with_its_document()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET closing_cash_method_id = NULL WHERE id = @id", ("id", rig.SessionId));
        var movement = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_OUT", amount = M(1000), reason = "VAULT_DROP", note = "tarde" } });

        var response = await PushAsync(rig, movement);

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(99000m, Dec((await GetSessionAsync(await CreateAdminClientAsync(), rig.SessionId))["expected_cash"]));
        Assert.Equal("CASH_MOVEMENT", await ScalarAsync<string>("SELECT after->>'document_type' FROM platform.audit_log WHERE action = 'cash.session.late_sync_unreconciled'"));
        Assert.Equal(PaymentMethodIds.Cash.ToString(), await ScalarAsync<string>("SELECT after->'candidate_cash_method_ids'->>0 FROM platform.audit_log WHERE action = 'cash.session.late_sync_unreconciled'"));
    }

    private async Task<(JsonNode Page, string Next)> PullFromAsync(Rig rig, string? cursor)
    {
        var url = cursor is null ? "/api/v1/sync/pull" : $"/api/v1/sync/pull?since={Uri.EscapeDataString(cursor)}";
        var response = await DeviceAsync(HttpMethod.Get, url, rig.Token);
        var page = await OkAsync(response);
        return (page, page["next_cursor"]!.GetValue<string>());
    }

    private async Task<string> DrainPullAsync(Rig rig)
    {
        string? cursor = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var (page, next) = await PullFromAsync(rig, cursor);
            cursor = next;
            if (!page["has_more"]!.GetValue<bool>())
            {
                return cursor;
            }
        }

        throw new InvalidOperationException("The pull did not finish");
    }

    [Fact]
    public async Task A_row_stamped_by_a_transaction_that_stays_open_keeps_the_cursor_behind_it_and_is_delivered_after_it_commits()
    {
        var rig = await NewRigAsync();
        var cursor = await DrainPullAsync(rig);
        var id = Guid.NewGuid();

        // The writer connects as the application role: the watermark must see its transaction id and start from the connection of the API (same role).
        await using var writer = new NpgsqlConnection(Fixture.AppConnectionString);
        await writer.OpenAsync();
        await using var writing = await writer.BeginTransactionAsync();
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO customers.customers (id, type, full_name, marketing_opt_in, is_system, status, search_text, created_at, updated_at, version) VALUES (@id, 'PERSON', 'Escritor lento', false, false, 'ACTIVE', '', @now, @now, 1)",
            writer,
            writing))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("now", DateTimeOffset.UtcNow);
            await insert.ExecuteNonQueryAsync();
        }

        // Rows committed after the writer started are held back too: the cursor does not pass the oldest transaction in flight.
        var later = await NewCustomerAsync(rig, "Posterior al escritor");
        var during = await PullFromAsync(rig, cursor);
        Assert.DoesNotContain(during.Page["customers"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == id);
        Assert.DoesNotContain(during.Page["customers"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == later);

        await writing.CommitAsync();
        var after = await PullFromAsync(rig, during.Next);

        Assert.Contains(after.Page["customers"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == id);
        Assert.Contains(after.Page["customers"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == later);
    }

    [Fact]
    public async Task Two_terminals_pushing_sales_of_the_same_customer_at_once_do_not_deadlock_and_apply_every_sale()
    {
        var first = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (secondTerminal, secondToken) = await PairTerminalAsync(admin, first.Cashier.RegisterId, "Segunda caja");
        var second = first with { Cashier = first.Cashier with { TerminalId = secondTerminal, DeviceToken = secondToken } };
        await EnableLoyaltyAsync(admin, "1000.0000");
        var customer = await NewCustomerAsync(first, "Cliente compartido");

        Task<JsonNode> Batch(Rig rig, string prefix) =>
            Task.Run(() => PushAsync(rig, [.. Enumerable.Range(0, 5).Select(index => Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-10 + index)), "sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), $"{prefix}-{index}", [SaleLine(rig.Product, 3500m, 1m)], 3500m, customerId: customer)))]));

        var results = await Task.WhenAll(Batch(first, "OFF-2L-A"), Batch(second, "OFF-2L-B"));

        foreach (var response in results)
        {
            for (var index = 0; index < 5; index++)
            {
                Assert.Equal("APPLIED", StatusOf(response, index));
            }
        }

        Assert.Equal(10, await CountAsync("sales.sales", $"customer_id = '{customer}'"));
        Assert.Equal(30, await ScalarAsync<int>("SELECT coalesce(sum(points), 0)::int FROM customers.customer_loyalty_entries WHERE customer_id = @c", ("c", customer)));
    }

    [Fact]
    public async Task An_online_sale_with_a_customer_and_a_coupon_takes_the_customer_lock_before_the_coupon_lock()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin, "Con cupón");
        var coupon = await CreateCouponAsync(admin, "ORDEN-CLI");
        var sale = await CouponAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer), "ORDEN-CLI");
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT 1 FROM customers.customers WHERE id = @id FOR UPDATE", holder, holding))
        {
            hold.Parameters.AddWithValue("id", customer);
            await hold.ExecuteScalarAsync();
        }

        var completing = Task.Run(() => CompleteAsync(till.Client, sale, CashPayment("9000.0000")));
        await Task.Delay(1500);
        var waiting = !completing.IsCompleted;
        bool couponFree;
        await using (var probe = new NpgsqlConnection(Fixture.ConnectionString))
        {
            await probe.OpenAsync();
            await using var probing = await probe.BeginTransactionAsync();
            await using var command = new NpgsqlCommand("SELECT 1 FROM sales.coupons WHERE id = @id FOR UPDATE NOWAIT", probe, probing);
            command.Parameters.AddWithValue("id", IdOf(coupon));
            try
            {
                await command.ExecuteScalarAsync();
                couponFree = true;
            }
            catch (PostgresException exception) when (exception.SqlState == "55P03")
            {
                couponFree = false;
            }
        }

        await holding.RollbackAsync();
        await completing;

        Assert.True(waiting, "the sale did not wait for the customer row");
        Assert.True(couponFree, "the sale locked the coupon before it had the customer");
    }

    [Fact]
    public async Task A_repair_that_rebuilt_a_sale_whose_event_was_not_consumed_yet_does_not_count_it_again_when_the_event_arrives()
    {
        var rig = await NewRigAsync();
        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "OFF-6-1", saleId: Guid.NewGuid()));
        Assert.Equal("APPLIED", StatusOf(response, 0));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var result = await sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today.AddDays(1), repair: true);
            await transaction.CommitAsync();
            Assert.True(result.IsSuccess);
        });
        await DispatchOutboxAsync();

        Assert.Equal(1, await ScalarAsync<long>("SELECT coalesce(sum(sales_count), 0) FROM reporting.sales_daily_facts WHERE variant_id = @v", ("v", rig.Product.VariantId)));
        Assert.Equal(3500m, await ScalarAsync<decimal>("SELECT coalesce(sum(total), 0) FROM reporting.sales_daily_facts WHERE variant_id = @v", ("v", rig.Product.VariantId)));
        Assert.Equal(1, await CountAsync("reporting.fact_projections", "kind = 'COMPLETED'"));
    }

    [Fact]
    public async Task Operations_of_the_same_millisecond_keep_the_order_of_the_body_and_a_customer_before_its_sale_is_applied_first_whatever_its_random_bits()
    {
        var rig = await NewRigAsync();
        var at = DateTimeOffset.UtcNow.AddMinutes(-3);
        (Guid Low, Guid High) Pair()
        {
            while (true)
            {
                var (first, second) = (OpIdAt(at), OpIdAt(at));
                if (string.CompareOrdinal(first.ToString(), second.ToString()) != 0)
                {
                    return string.CompareOrdinal(first.ToString(), second.ToString()) < 0 ? (first, second) : (second, first);
                }
            }
        }

        var (low, high) = Pair();
        var customer = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var customerOp = Op(high, "customer.created_offline", new { customer = new { id = customer, name = "Creado primero" } });
        var saleOp = Op(low, "sale.completed_offline", SaleDoc(rig, saleId, "OFF-8-1", [SaleLine(rig.Product, 3500m, 1m)], 3500m, customerId: customer));

        // The sale id sorts before the customer id, but the customer comes first in the body: the sale must find it.
        var response = await PushAsync(rig, customerOp, saleOp);

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal(customer, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));

        // Reversed in the body, the sale goes first and the customer does not exist yet; the results stay in body order.
        var (lowTwo, highTwo) = Pair();
        var customerTwo = Guid.NewGuid();
        var saleTwo = Guid.NewGuid();
        var reversed = await PushAsync(
            rig,
            Op(lowTwo, "sale.completed_offline", SaleDoc(rig, saleTwo, "OFF-8-2", [SaleLine(rig.Product, 3500m, 1m)], 3500m, customerId: customerTwo)),
            Op(highTwo, "customer.created_offline", new { customer = new { id = customerTwo, name = "Creado después" } }));

        Assert.Equal("CONFLICT", StatusOf(reversed, 0));
        Assert.Equal("APPLIED", StatusOf(reversed, 1));
        Assert.Equal(lowTwo, Guid.Parse(reversed["results"]![0]!["op_id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Offline_customers_and_cash_movements_are_audited_with_the_terminal_and_marked_as_claimed()
    {
        var rig = await NewRigAsync();
        var customer = Guid.NewGuid();
        var movement = Guid.NewGuid();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);

        var response = await PushAsync(
            rig,
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "customer.created_offline", new { customer = new { id = customer, name = "Auditada" } }),
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "cash.movement_offline", new { movement = new { id = movement, cash_session_id = rig.SessionId, type = "CASH_OUT", amount = M(1000), reason = "VAULT_DROP", note = "tarde", user_id = rig.Cashier.User.Id } }));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal("APPLIED", StatusOf(response, 1));
        foreach (var (action, entity) in new[] { ("customers.customer.created", customer.ToString()), ("cash.movement.recorded", movement.ToString()), ("cash.session.late_sync", rig.SessionId.ToString()) })
        {
            Assert.Equal(rig.TerminalId, await ScalarAsync<Guid>("SELECT terminal_id FROM platform.audit_log WHERE action = @a AND entity_id = @e", ("a", action), ("e", entity)));
            Assert.Equal("offline_sync", await ScalarAsync<string>("SELECT after->>'source' FROM platform.audit_log WHERE action = @a AND entity_id = @e", ("a", action), ("e", entity)));
        }

        Assert.Equal("true", await ScalarAsync<string>("SELECT after->>'operator_claimed_by_terminal' FROM platform.audit_log WHERE action = 'cash.movement.recorded' AND entity_id = @e", ("e", movement.ToString())));
    }

    [Fact]
    public async Task A_merge_without_a_target_is_refused_when_the_default_match_no_longer_holds_the_phone_but_an_explicit_target_works()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, _, conflict) = await DuplicateAsync(rig, "+573004445566");
        var other = await NewCustomerAsync(rig, "Otra persona");
        await ExecuteSqlAsync("UPDATE customers.customers SET phone_e164 = NULL WHERE id = @id", ("id", existing));

        var stale = await ResolveAsync(admin, conflict, new { resolution = "MERGE", note = "misma persona" });

        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(stale));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));

        var explicitTarget = await ResolveAsync(admin, conflict, new { resolution = "MERGE", merge_target_id = other, note = "elegido" });

        Assert.Equal(HttpStatusCode.OK, explicitTarget.StatusCode);
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
    }
}
