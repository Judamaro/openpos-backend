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
    public async Task A_merge_points_the_aliases_that_ended_at_the_duplicate_to_the_customer_that_stays_and_a_new_customer_with_its_document_ends_there_too()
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
        Assert.Equal(existing, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", again)));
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
    public async Task An_offline_cash_sale_must_carry_the_rounding_adjustment_of_the_business_rule()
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

        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 0));
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 2));
        Assert.Equal(1, await SalesCountAsync());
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
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<FactsRebuilder>().VerifyAsync(day, day, repair: true);
            locked.SetResult();
            await release.Task;
            await transaction.CommitAsync();
        }));
        await locked.Task;
        var projection = Task.Run(() => WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var facts = new FactSet(
                [new SalesDailyFact { Date = day, BranchId = Guid.NewGuid(), RegisterId = Guid.NewGuid(), CashierId = Guid.NewGuid(), VariantId = Guid.NewGuid(), CategoryId = Guid.NewGuid() }],
                []);
            await sp.GetRequiredService<IFactsStore>().AddSaleAsync(facts, CancellationToken.None);
            await transaction.CommitAsync();
        }));
        await Task.Delay(1500);
        var projectionWaited = !projection.IsCompleted;
        release.SetResult();
        await holding;
        await projection;
        Assert.True(projectionWaited, "the projector did not wait for the rebuild that holds the day");
    }
}
