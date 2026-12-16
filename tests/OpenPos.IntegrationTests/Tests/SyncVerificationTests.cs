// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// O5 verification of the offline block: property tests of the idempotency of the push (the same queue applied once or many times, in shuffled and
/// duplicated lots, leaves the same state), the boundary of the clock skew correction, and the rows of the OFF-03 policy table that had no test of their own.
/// </summary>
public sealed class SyncVerificationTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    // ----- idempotency as a property ------------------------------------------------------------------------------------------

    private sealed record Queue(object[] Operations, string[] ExpectedStatuses);

    /// <summary>
    /// A queue of every kind of operation, in the order the cashier made them: customers (one merged by document, two sharing a phone), sales with block and
    /// provisional numbers, with a customer that was merged, with a customer that does not exist and over the stock, cash movements and two broken operations.
    /// </summary>
    private async Task<Queue> BuildQueueAsync(Rig rig, Product tracked, string tag, DateTimeOffset start)
    {
        var block = await ReserveBlockAsync(rig);
        var anaId = Guid.NewGuid();
        var duplicateId = Guid.NewGuid();
        var phoneOwnerId = Guid.NewGuid();
        var phoneCloneId = Guid.NewGuid();
        var phone = $"+57311{tag}0001";
        var operations = new List<(object Operation, string Status)>();
        var offset = 0;
        DateTimeOffset Next() => start.AddMilliseconds(5 * offset++);
        Guid NextOpId() => OpIdAt(Next());

        void Add(string type, object payload, string status) => operations.Add((Op(NextOpId(), type, payload, start), status));
        object Customer(Guid id, string name, string? document = null, string? phoneNumber = null) =>
            new { customer = new { id, name, document_type = document is null ? null : "CC", document_number = document, phone = phoneNumber } };

        Add("customer.created_offline", Customer(anaId, "Ana " + tag, $"9{tag}001"), "APPLIED");
        Add("customer.created_offline", Customer(duplicateId, "Ana otra vez " + tag, $"9{tag}001"), "APPLIED");
        Add("customer.created_offline", Customer(phoneOwnerId, "Dueño " + tag, $"9{tag}002", phone), "APPLIED");
        Add("customer.created_offline", Customer(phoneCloneId, "Clon " + tag, $"9{tag}003", phone), "CONFLICT");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), TicketOf(block.Prefix, block.From), [SaleLine(tracked, 3500m, 2m)], 7000m, block.Id, anaId), "APPLIED");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), TicketOf(block.Prefix, block.From + 1), [SaleLine(tracked, 3500m, 1m)], 3500m, block.Id, duplicateId), "APPLIED");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), $"OFF-{rig.TerminalId:N}-{tag}1", [SaleLine(rig.Product, 3500m, 3m)], 10500m), "APPLIED");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), TicketOf(block.Prefix, block.From + 2), [SaleLine(rig.Product, 3500m, 1m)], 3500m, block.Id, Guid.NewGuid()), "CONFLICT");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), TicketOf(block.Prefix, block.From + 3), [SaleLine(tracked, 3500m, 40m)], 140000m, block.Id), "APPLIED");
        Add("cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_IN", amount = M(1000), reason = "FLOAT_IN", note = tag } }, "APPLIED");
        Add("cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_OUT", amount = M(500), reason = "VAULT_DROP", note = tag } }, "APPLIED");
        Add("sale.completed_offline", new { sale = new { id = Guid.NewGuid() } }, "REJECTED");
        Add("sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), TicketOf(block.Prefix, block.From + 5000), [SaleLine(rig.Product, 3500m, 1m)], 3500m, block.Id), "REJECTED");
        Add("inventory.adjusted_offline", new { }, "REJECTED");
        return new Queue([.. operations.Select(pair => pair.Operation)], [.. operations.Select(pair => pair.Status)]);
    }

    private async Task<long[]> StateAsync(Rig rig, Product tracked, Guid branchId) =>
    [
        await CountAsync("sales.sales"),
        await CountAsync("sales.payments"),
        await CountAsync("sales.sales", "customer_id <> '01930000-0000-7000-8000-00000000c001'"),
        await CountAsync("customers.customers"),
        await CountAsync("cash.cash_movements"),
        await CountAsync("cash.cash_session_entries"),
        await CountAsync("inventory.stock_movements"),
        await CountAsync("inventory.stock_discrepancies"),
        (long)(await StockAsync(branchId, tracked.VariantId) * 1000m),
        await CountAsync("sync.sync_operations"),
        await CountAsync("sync.sync_operations", "status = 'APPLIED'"),
        await CountAsync("sync.sync_operations", "status = 'CONFLICT'"),
        await CountAsync("sync.sync_operations", "status = 'REJECTED'"),
        await CountAsync("sync.sync_conflicts"),
        await CountAsync("sync.sync_id_aliases"),
        await CountAsync("platform.outbox", "type NOT LIKE 'sync.batch%'"),
        await ScalarAsync<long>("SELECT coalesce(sum(amount), 0)::bigint FROM cash.cash_session_entries WHERE session_id = @s", ("s", rig.SessionId)),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task A_queue_pushed_in_shuffled_duplicated_and_repeated_lots_leaves_the_state_of_pushing_it_once(int seed)
    {
        var rig = await NewRigAsync();
        var (tracked, branchId, _) = await TrackedProductAsync("Rastreado", "3500.0000", "100");
        var rng = new Random(seed);
        var start = DateTimeOffset.UtcNow.AddHours(-3);

        // Reference: the queue of the run A pushed once, as one lot.
        var before = await StateAsync(rig, tracked, branchId);
        var reference = await BuildQueueAsync(rig, tracked, "10", start);
        var once = await PushAsync(rig, reference.Operations);
        var afterOnce = await StateAsync(rig, tracked, branchId);
        Assert.True(
            reference.ExpectedStatuses.SequenceEqual(Enumerable.Range(0, reference.Operations.Length).Select(index => StatusOf(once, index))),
            string.Join(",", Enumerable.Range(0, reference.Operations.Length).Select(index => StatusOf(once, index) + (once["results"]![index]!["error"] is { } error ? ":" + error["code"] + "/" + error["detail"] : string.Empty))));
        var expectedDelta = afterOnce.Zip(before, (after, was) => after - was).ToArray();

        // Same structure, other ids: pushed in contiguous lots of random size (the order between lots is the one of the queue), shuffled and with
        // duplicates inside each lot, and then every lot pushed again a random number of times.
        var queue = await BuildQueueAsync(rig, tracked, "20", start.AddMinutes(30));
        var lots = new List<object[]>();
        for (var index = 0; index < queue.Operations.Length;)
        {
            var size = Math.Min(rng.Next(1, 6), queue.Operations.Length - index);
            var lot = queue.Operations.Skip(index).Take(size).ToList();
            lot.AddRange(lot.Where(_ => rng.Next(3) == 0).ToList());
            var shuffled = lot.ToArray();
            rng.Shuffle(shuffled);
            lots.Add(shuffled);
            index += size;
        }

        var statuses = new Dictionary<Guid, string>();
        foreach (var lot in lots)
        {
            var response = await PushAsync(rig, lot);
            for (var index = 0; index < lot.Length; index++)
            {
                var opId = (Guid)lot[index].GetType().GetProperty("op_id")!.GetValue(lot[index])!;
                if (StatusOf(response, index) != "DUPLICATE")
                {
                    statuses[opId] = StatusOf(response, index);
                }
            }
        }

        var afterLots = await StateAsync(rig, tracked, branchId);
        for (var round = 0; round < rng.Next(2, 5); round++)
        {
            var replay = lots[rng.Next(lots.Count)];
            var again = await PushAsync(rig, replay);
            for (var index = 0; index < replay.Length; index++)
            {
                Assert.Equal("DUPLICATE", StatusOf(again, index));
            }
        }

        Assert.Equal(afterLots, await StateAsync(rig, tracked, branchId));
        Assert.Equal(queue.ExpectedStatuses.Length, statuses.Count);
        Assert.Equal(expectedDelta, afterLots.Zip(afterOnce, (after, was) => after - was).ToArray());
    }

    // ----- clock skew boundary (OFF-02 RN-7) ----------------------------------------------------------------------------------

    [Theory]
    [InlineData(300000, false)]
    [InlineData(-300000, false)]
    [InlineData(300001, true)]
    [InlineData(-300001, true)]
    [InlineData(0, false)]
    public async Task The_skew_is_corrected_only_when_it_is_strictly_above_five_minutes(long skewMs, bool corrected)
    {
        var rig = await NewRigAsync();
        var deviceTime = DateTimeOffset.UtcNow.AddMinutes(-40);
        await ExecuteSqlAsync("UPDATE organization.terminals SET clock_skew_ms = @s WHERE id = @id", ("s", skewMs), ("id", rig.TerminalId));
        var saleId = Guid.NewGuid();

        await PushAsync(rig, Op(OpIdAt(deviceTime), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-S-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m), deviceTime));

        var issued = await ScalarAsync<DateTime>("SELECT issued_at FROM sales.sales WHERE id = @id", ("id", saleId));
        var expected = corrected ? deviceTime.UtcDateTime.AddMilliseconds(-skewMs) : deviceTime.UtcDateTime;
        Assert.InRange(Math.Abs((issued - expected).TotalSeconds), 0, 1);
        Assert.Equal(corrected ? skewMs : null, await ScalarAsync<long?>("SELECT clock_skew_ms FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(DateTimeKind.Utc, DateTime.SpecifyKind(issued, DateTimeKind.Utc).Kind);
    }

    // ----- rows of the OFF-03 policy table ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_of_an_archived_product_is_applied_as_charged_and_opens_no_conflict()
    {
        var rig = await NewRigAsync();
        var archived = await PlainProductAsync("Archivado", "2000.0000");
        await ExecuteSqlAsync("UPDATE catalog.products SET status = 'ARCHIVED' WHERE id = (SELECT product_id FROM catalog.product_variants WHERE id = @v)", ("v", archived.VariantId));
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-A-1", [SaleLine(archived, 2000m, 2m)], 4000m)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(4000m, await ScalarAsync<decimal>("SELECT total FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(0, await CountAsync("sync.sync_conflicts"));
        Assert.Equal("v1", await ScalarAsync<string>("SELECT catalog_snapshot_version FROM sales.sales WHERE id = @id", ("id", saleId)));
    }

    [Fact]
    public async Task A_price_different_from_the_catalog_is_applied_as_charged_and_opens_no_conflict()
    {
        var rig = await NewRigAsync("3500.0000");
        var saleId = Guid.NewGuid();

        // The terminal still had an older price list: 3000 where the catalog says 3500.
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-B-1", [SaleLine(rig.Product, 3000m, 2m)], 6000m, snapshot: "v0")));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(6000m, await ScalarAsync<decimal>("SELECT total FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(3000m, await ScalarAsync<decimal>("SELECT unit_price FROM sales.sale_lines WHERE sale_id = @id", ("id", saleId)));
        Assert.Equal("v0", await ScalarAsync<string>("SELECT catalog_snapshot_version FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(0, await CountAsync("sync.sync_conflicts"));
    }

    [Fact]
    public async Task A_sale_with_a_customer_earns_the_loyalty_points_of_the_charged_total_once()
    {
        var rig = await NewRigAsync("10000.0000");
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customerId = await NewCustomerAsync(admin);
        var operation = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "OFF-F-1", unitPrice: 10000m, quantity: 2m, customerId: customerId);

        await PushAsync(rig, operation);
        await PushAsync(rig, operation);

        Assert.Equal(20, await PointsAsync(admin, customerId));
        Assert.Equal(1, await OutboxCountAsync("loyalty.points_earned"));
    }

    [Fact]
    public async Task A_sale_of_a_cashier_disabled_since_is_still_applied()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var disabled = await admin.PostAsync($"/api/v1/users/{rig.Cashier.User.Id}/disable", null);
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "OFF-U-1"));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(1, await SalesCountAsync());
    }

    [Fact]
    public async Task The_modifiers_of_an_offline_sale_consume_the_stock_of_their_option_and_the_sale_keeps_its_sub_lines()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var cheese = await CreateProductAsync(admin, "Queso tajado", "500.0000", sku: "QUE-0001", cost: "1000.0000");
        var cheeseVariant = cheese["variant"]!["id"]!.GetValue<Guid>();
        var stocked = await admin.PostAsJsonAsync(
            "/api/v1/stock-adjustments",
            new { branch_id = rig.Cashier.BranchId, reason_code = "CORRECTION", post = true, lines = new[] { new { variant_id = cheeseVariant, quantity_delta = "10", unit_cost = "1000.0000" } } },
            Json);
        Assert.Equal(HttpStatusCode.Created, stocked.StatusCode);
        var group = await CreatedAsync(admin, "/api/v1/modifier-groups", new { name = "Extras", min_select = 0, max_select = 3, options = new object[] { new { name = "Extra queso", price_delta = "2000.0000", consumes_variant_id = cheeseVariant, consumes_quantity = "1.000" } } });
        var optionId = group["options"]![0]!["id"]!.GetValue<Guid>();
        var burger = await CreatedAsync(admin, "/api/v1/products", new { name = "Hamburguesa", track_stock = false, variant = new { sku = "HAM-0001", price = "18000.0000", cost = "1000.0000" } });
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, $"/api/v1/products/{IdOf(burger)}/modifier-groups", new { group_ids = new[] { IdOf(group) } }, ETagOf(await admin.GetAsync($"/api/v1/products/{IdOf(burger)}")))).StatusCode);
        var parent = new Product(burger["variant"]!["id"]!.GetValue<Guid>(), "HAM-0001");
        var saleId = Guid.NewGuid();
        var line = new
        {
            id = Guid.NewGuid(),
            variant_id = parent.VariantId,
            quantity = "2.000",
            unit_price = M(18000),
            gross_amount = M(36000),
            discount_amount = M(0),
            document_discount_share = M(0),
            net_amount = M(36000),
            tax_amount = M(0),
            total = M(36000),
            taxes = Array.Empty<object>(),
            modifiers = new[] { new { id = Guid.NewGuid(), option_id = optionId, name = "Extra queso", unit_price = M(2000), gross_amount = M(4000), discount_amount = M(0), document_discount_share = M(0), net_amount = M(4000), tax_amount = M(0), total = M(4000), taxes = Array.Empty<object>() } },
        };

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-X-1", [line], 40000m)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(8m, await StockAsync(rig.Cashier.BranchId, cheeseVariant));
        Assert.Equal(2, await CountAsync("sales.sale_lines", $"sale_id = '{saleId}'"));
        Assert.True(await ScalarAsync<bool>("SELECT offline_origin FROM inventory.stock_movements WHERE variant_id = @v AND source_id = @s", ("v", cheeseVariant), ("s", saleId)));
    }

    [Fact]
    public async Task An_unexpected_failure_is_answered_but_not_remembered_so_the_same_operation_can_be_sent_again()
    {
        var rig = await NewRigAsync();
        var operation = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "OFF-E-1");
        await ExecuteSqlAsync("CREATE FUNCTION sales.fail_offline_sale() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected fault'; END $$");
        await ExecuteSqlAsync("CREATE TRIGGER fail_offline_sale BEFORE INSERT ON sales.sales FOR EACH ROW EXECUTE FUNCTION sales.fail_offline_sale()");

        JsonNode failed;
        try
        {
            failed = await PushAsync(rig, operation);
        }
        finally
        {
            await ExecuteSqlAsync("DROP TRIGGER fail_offline_sale ON sales.sales");
            await ExecuteSqlAsync("DROP FUNCTION sales.fail_offline_sale()");
        }

        Assert.Equal("REJECTED", StatusOf(failed, 0));
        Assert.Equal("OPERATION_FAILED", ErrorCodeOf(failed, 0));
        Assert.Equal(0, await CountAsync("sync.sync_operations"));
        Assert.Equal(0, await SalesCountAsync());
        var retried = await PushAsync(rig, operation);
        Assert.Equal("APPLIED", StatusOf(retried, 0));
        Assert.Equal(1, await SalesCountAsync());
    }
}
