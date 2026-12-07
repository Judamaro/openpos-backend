// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OFF-02: the idempotent push of the offline queue and the pull of what changed on the server.</summary>
public sealed class SyncPushTests(OpenPosFixture fixture) : MarketingTestBase(fixture)
{
    private const string DeviceTokenHeader = "X-Device-Token";

    /// <summary>A terminal with an open cash session and a taxless product.</summary>
    private sealed record Rig(CashierSession Cashier, Guid SessionId, Product Product)
    {
        public Guid TerminalId => Cashier.TerminalId;

        public string Token => Cashier.DeviceToken;
    }

    private async Task<Rig> NewRigAsync(string price = "3500.0000")
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);
        var product = await PlainProductAsync("Café", price);
        return new Rig(cashier, IdOf(session), product);
    }

    private Task<HttpResponseMessage> DeviceAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Add(DeviceTokenHeader, token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return Client.SendAsync(request);
    }

    private static object Op(Guid opId, string type, object payload, DateTimeOffset? createdAt = null) =>
        new { op_id = opId, type, client_created_at = createdAt ?? DateTimeOffset.UtcNow.AddMinutes(-1), payload };

    private static Guid OpIdAt(DateTimeOffset at) => Guid.CreateVersion7(at);

    private static string M(decimal value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    private static object SaleLine(Product product, decimal unitPrice, decimal quantity, decimal tax = 0m, object? taxes = null)
    {
        var gross = unitPrice * quantity;
        return new
        {
            id = Guid.NewGuid(),
            variant_id = product.VariantId,
            quantity = quantity.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
            unit_price = M(unitPrice),
            gross_amount = M(gross),
            discount_amount = M(0),
            document_discount_share = M(0),
            net_amount = M(gross),
            tax_amount = M(tax),
            total = M(gross + tax),
            taxes = taxes ?? Array.Empty<object>(),
        };
    }

    private static object SaleDoc(Rig rig, Guid saleId, string ticket, object[] lines, decimal total, Guid? blockId = null, Guid? customerId = null, string? couponCode = null, object? documentDiscount = null, decimal subtotal = -1m, decimal tax = 0m, decimal discount = 0m, string? method = null, string? snapshot = "v1")
    {
        var payment = new { id = Guid.NewGuid(), method_id = method is null ? PaymentMethodIds.Cash : Guid.Parse(method), amount = M(total), tendered = M(total), reference = (string?)null };
        return new
        {
            sale = new
            {
                id = saleId,
                cash_session_id = rig.SessionId,
                cashier_id = rig.Cashier.User.Id,
                customer_id = customerId,
                ticket_number = ticket,
                ticket_block_id = blockId,
                catalog_snapshot_version = snapshot,
                lines,
                document_discount = documentDiscount,
                coupon_code = couponCode,
                totals = new { subtotal = M(subtotal < 0 ? total - tax : subtotal), discount_total = M(discount), tax_total = M(tax), total = M(total), rounding_adjustment = M(0) },
                payments = new[] { payment },
            },
        };
    }

    private object SimpleSaleOp(Rig rig, Guid opId, string ticket, decimal unitPrice = 3500m, decimal quantity = 1m, Guid? blockId = null, Guid? saleId = null, Guid? customerId = null, DateTimeOffset? createdAt = null) =>
        Op(opId, "sale.completed_offline", SaleDoc(rig, saleId ?? Guid.NewGuid(), ticket, [SaleLine(rig.Product, unitPrice, quantity)], unitPrice * quantity, blockId, customerId), createdAt);

    private async Task<JsonNode> PushAsync(Rig rig, params object[] operations) => await PushAsync(rig.Token, rig.TerminalId, operations);

    private async Task<JsonNode> PushAsync(string token, Guid terminalId, object[] operations)
    {
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", token, new { terminal_id = terminalId, operations });
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private static string StatusOf(JsonNode response, int index) => response["results"]![index]!["status"]!.GetValue<string>();

    private static string ErrorCodeOf(JsonNode response, int index) => response["results"]![index]!["error"]!["code"]!.GetValue<string>();

    private async Task<(Guid Id, string Prefix, long From, long To)> ReserveBlockAsync(Rig rig)
    {
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", rig.Token);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var block = await ReadAsync(response);
        return (block["id"]!.GetValue<Guid>(), block["prefix"]!.GetValue<string>(), block["range_from"]!.GetValue<long>(), block["range_to"]!.GetValue<long>());
    }

    private static string TicketOf(string prefix, long number) => prefix + number.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);

    private Task<long> SalesCountAsync() => CountAsync("sales.sales");

    // ----- envelope (RN-1) ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Push_WithoutTokenOrWithAnUnknownOne_IsUnauthenticated()
    {
        var rig = await NewRigAsync();
        var body = new { terminal_id = rig.TerminalId, operations = new[] { SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow), "OFF-X-1") } };

        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", null, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", "bogus", body)).StatusCode);
    }

    [Fact]
    public async Task Push_ForAnotherTerminal_IsForbiddenAsTerminalMismatch()
    {
        var rig = await NewRigAsync();
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { terminal_id = Guid.NewGuid(), operations = new[] { SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow), "OFF-X-1") } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("TERMINAL_MISMATCH", await CodeOf(response));
        Assert.Equal(0, await SalesCountAsync());
    }

    [Fact]
    public async Task Push_WithABadEnvelope_IsRejectedWithValidationFailed()
    {
        var rig = await NewRigAsync();
        var good = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow), "OFF-X-1");
        var notV7 = Op(Guid.NewGuid(), "sale.completed_offline", new { });

        var empty = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { terminal_id = rig.TerminalId, operations = Array.Empty<object>() });
        var tooMany = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { terminal_id = rig.TerminalId, operations = Enumerable.Repeat(good, 101).ToArray() });
        var badId = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { terminal_id = rig.TerminalId, operations = new[] { notV7 } });
        var noTerminal = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", rig.Token, new { operations = new[] { good } });

        foreach (var response in new[] { empty, tooMany, badId, noTerminal })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("VALIDATION_FAILED", await CodeOf(response));
        }
    }

    [Fact]
    public async Task Push_AnUnknownType_IsRejectedAndRememberedAsRejected()
    {
        var rig = await NewRigAsync();
        var opId = OpIdAt(DateTimeOffset.UtcNow);

        var first = await PushAsync(rig, Op(opId, "inventory.count_offline", new { }));
        var again = await PushAsync(rig, Op(opId, "inventory.count_offline", new { }));

        Assert.Equal("REJECTED", StatusOf(first, 0));
        Assert.Equal("UNKNOWN_OPERATION", ErrorCodeOf(first, 0));
        Assert.Equal("DUPLICATE", StatusOf(again, 0));
        Assert.Equal("UNKNOWN_OPERATION", ErrorCodeOf(again, 0));
        Assert.Equal("REJECTED", await ScalarAsync<string>("SELECT status FROM sync.sync_operations WHERE op_id = @id", ("id", opId)));
    }

    // ----- idempotency (RN-2) -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_batch_of_ten_sales_sent_again_returns_ten_duplicates_without_duplicating_anything()
    {
        var rig = await NewRigAsync();
        var block = await ReserveBlockAsync(rig);
        var baseTime = DateTimeOffset.UtcNow.AddMinutes(-30);
        var operations = Enumerable.Range(0, 10)
            .Select(index => SimpleSaleOp(rig, OpIdAt(baseTime.AddSeconds(index)), TicketOf(block.Prefix, block.From + index), blockId: block.Id))
            .ToArray();

        var first = await PushAsync(rig, operations);
        var paymentsAfterFirst = await CountAsync("sales.payments");
        var ledgerAfterFirst = await LedgerCountAsync(rig.SessionId);
        var second = await PushAsync(rig, operations);

        for (var index = 0; index < 10; index++)
        {
            Assert.Equal("APPLIED", StatusOf(first, index));
            Assert.Equal("DUPLICATE", StatusOf(second, index));
            Assert.Equal(first["results"]![index]!["document_id"]!.GetValue<Guid>(), second["results"]![index]!["document_id"]!.GetValue<Guid>());
        }

        Assert.Equal(10, await SalesCountAsync());
        Assert.Equal(paymentsAfterFirst, await CountAsync("sales.payments"));
        Assert.Equal(ledgerAfterFirst, await LedgerCountAsync(rig.SessionId));
        Assert.Equal(10, await CountAsync("sync.sync_operations"));
    }

    [Fact]
    public async Task Applying_the_same_batch_many_times_leaves_the_same_state_as_applying_it_once()
    {
        var rig = await NewRigAsync();
        var tracked = await TrackedProductAsync("Rastreado", "3500.0000", "50");
        var customerOp = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-20)), "customer.created_offline", new { customer = new { id = Guid.NewGuid(), name = "Ana", document_type = "CC", document_number = "123456", phone = "+573001112233" } });
        var movement = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-19)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_IN", amount = M(1000), reason = "FLOAT_IN", note = "x" } });
        var sale = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-18)), "sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), "OFF-T-1", [SaleLine(tracked.Product, 3500m, 2m)], 7000m));
        var bad = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-17)), "sale.completed_offline", new { sale = new { id = Guid.NewGuid() } });
        var batch = new[] { customerOp, movement, sale, bad };

        await PushAsync(rig, batch);
        var snapshot = await StateAsync(tracked.Product.VariantId, tracked.BranchId);
        for (var round = 0; round < 3; round++)
        {
            var again = await PushAsync(rig, batch);
            for (var index = 0; index < 4; index++)
            {
                Assert.Equal("DUPLICATE", StatusOf(again, index));
            }
        }

        Assert.Equal(snapshot, await StateAsync(tracked.Product.VariantId, tracked.BranchId));
    }

    private async Task<string> StateAsync(Guid variantId, Guid branchId) =>
        string.Join(
            "|",
            await CountAsync("sales.sales"),
            await CountAsync("sales.payments"),
            await CountAsync("customers.customers"),
            await CountAsync("cash.cash_movements"),
            await CountAsync("cash.cash_session_entries"),
            await CountAsync("inventory.stock_movements"),
            await StockAsync(branchId, variantId),
            await CountAsync("sync.sync_operations"),
            await CountAsync("sync.sync_conflicts"),
            await CountAsync("platform.outbox", "type NOT LIKE 'sync.%'"));

    [Fact]
    public async Task Two_pushes_of_the_same_terminal_at_the_same_time_are_serialized()
    {
        var rig = await NewRigAsync();
        var baseTime = DateTimeOffset.UtcNow.AddMinutes(-30);
        var operations = Enumerable.Range(0, 6).Select(index => SimpleSaleOp(rig, OpIdAt(baseTime.AddSeconds(index)), $"OFF-C-{index}")).ToArray();

        var results = await Task.WhenAll(PushAsync(rig, operations), PushAsync(rig, operations));

        var statuses = results.SelectMany(result => result["results"]!.AsArray().Select(item => item!["status"]!.GetValue<string>())).ToList();
        Assert.Equal(6, statuses.Count(status => status == "APPLIED"));
        Assert.Equal(6, statuses.Count(status => status == "DUPLICATE"));
        Assert.Equal(6, await SalesCountAsync());
    }

    [Fact]
    public async Task The_same_op_id_twice_in_one_batch_applies_once_and_answers_duplicate_for_the_repeat()
    {
        var rig = await NewRigAsync();
        var operation = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-5)), "OFF-D-1");

        var response = await PushAsync(rig, operation, operation);

        Assert.Equal(new[] { "APPLIED", "DUPLICATE" }, new[] { StatusOf(response, 0), StatusOf(response, 1) });
        Assert.Equal(1, await SalesCountAsync());
    }

    // ----- order and isolation (RN-3) -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Operations_are_applied_in_op_id_order_whatever_the_order_of_the_body()
    {
        var rig = await NewRigAsync();
        var earlier = OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-30));
        var later = OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-10));
        var customer = (Guid Id, string Name) => new { customer = new { id = Id, name = Name, document_type = "CC", document_number = "998877" } };
        var firstCustomerId = Guid.NewGuid();
        var secondCustomerId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(later, "customer.created_offline", customer(secondCustomerId, "Segunda")), Op(earlier, "customer.created_offline", customer(firstCustomerId, "Primera")));

        // The body lists the later operation first, but the earlier one created the customer: the later one merged into it.
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal(firstCustomerId, response["results"]![1]!["document_id"]!.GetValue<Guid>());
        Assert.Equal(firstCustomerId, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE document_number = '998877'"));
        Assert.Equal("Primera", await ScalarAsync<string>("SELECT full_name FROM customers.customers WHERE document_number = '998877'"));
    }

    [Fact]
    public async Task A_failing_operation_does_not_roll_back_the_others_and_the_batch_continues()
    {
        var rig = await NewRigAsync();
        var start = DateTimeOffset.UtcNow.AddMinutes(-30);
        var goodSale = SimpleSaleOp(rig, OpIdAt(start), "OFF-G-1");
        var unknownVariant = Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), "OFF-G-2", [SaleLine(new Product(Guid.NewGuid(), "NOPE"), 1000m, 1m)], 1000m));
        var goodCustomer = Op(OpIdAt(start.AddSeconds(2)), "customer.created_offline", new { customer = new { id = Guid.NewGuid(), name = "Luis" } });
        var brokenCustomer = Op(OpIdAt(start.AddSeconds(3)), "customer.created_offline", new { customer = new { id = Guid.NewGuid(), name = "" } });

        var response = await PushAsync(rig, goodSale, unknownVariant, goodCustomer, brokenCustomer);

        Assert.Equal(new[] { "APPLIED", "REJECTED", "APPLIED", "REJECTED" }, Enumerable.Range(0, 4).Select(index => StatusOf(response, index)).ToArray());
        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 1));
        Assert.Equal("CUSTOMER_INVALID", ErrorCodeOf(response, 3));
        Assert.Equal(1, await SalesCountAsync());
        Assert.Equal(4, await CountAsync("sync.sync_operations"));
        Assert.Equal(2, await CountAsync("sync.sync_operations", "status = 'REJECTED'"));
        Assert.Equal(1, await CountAsync("customers.customers", "full_name = 'Luis'"));
    }

    // ----- sale: coherence, dates, numbering ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_whose_arithmetic_does_not_add_up_is_rejected_with_the_detail()
    {
        var rig = await NewRigAsync();
        var line = SaleLine(rig.Product, 3500m, 2m);
        var doc = SaleDoc(rig, Guid.NewGuid(), "OFF-B-1", [line], 6999m);

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "sale.completed_offline", doc));

        Assert.Equal("REJECTED", StatusOf(response, 0));
        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 0));
        Assert.Contains("total", response["results"]![0]!["error"]!["detail"]!.GetValue<string>());
        Assert.Equal(0, await SalesCountAsync());
    }

    [Fact]
    public async Task A_sale_paid_with_store_credit_or_that_does_not_cover_the_total_is_rejected()
    {
        var rig = await NewRigAsync();
        var storeCredit = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), "OFF-S-1", [SaleLine(rig.Product, 3500m, 1m)], 3500m, method: (await ScalarAsync<Guid>("SELECT id FROM cash.payment_methods WHERE kind = 'STORE_CREDIT' LIMIT 1")).ToString()));
        var underpaid = SaleDoc(rig, Guid.NewGuid(), "OFF-S-2", [SaleLine(rig.Product, 3500m, 1m)], 3500m);
        var underpaidJson = JsonSerializer.SerializeToNode(underpaid, Json)!;
        underpaidJson["sale"]!["payments"]![0]!["amount"] = M(1000);
        underpaidJson["sale"]!["payments"]![0]!["tendered"] = M(1000);

        var response = await PushAsync(rig, storeCredit, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "sale.completed_offline", underpaidJson));

        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 0));
        Assert.Equal("SALE_INVALID", ErrorCodeOf(response, 1));
        Assert.Contains("cover", response["results"]![1]!["error"]!["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_sale_stores_the_document_of_the_client_the_offline_origin_and_the_snapshot_version()
    {
        var rig = await NewRigAsync();
        var created = DateTimeOffset.UtcNow.AddMinutes(-3);
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(OpIdAt(created), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-A-1", [SaleLine(rig.Product, 3200m, 2m)], 6400m, snapshot: "cat-77"), created));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(saleId, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal("COMPLETED", await ScalarAsync<string>("SELECT status FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(6400m, await ScalarAsync<decimal>("SELECT total FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.True(await ScalarAsync<bool>("SELECT offline_origin FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal("cat-77", await ScalarAsync<string>("SELECT catalog_snapshot_version FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.InRange(Math.Abs((await ScalarAsync<DateTime>("SELECT client_created_at FROM sales.sales WHERE id = @id", ("id", saleId)) - created.UtcDateTime).TotalSeconds), 0, 1);
        Assert.InRange((DateTimeOffset.UtcNow - await ScalarAsync<DateTime>("SELECT completed_at FROM sales.sales WHERE id = @id", ("id", saleId))).TotalSeconds, -5, 60);
        Assert.Equal(3200m, await ScalarAsync<decimal>("SELECT unit_price FROM sales.sale_lines WHERE sale_id = @id", ("id", saleId)));
        Assert.Equal(1, await CountAsync("sales.payments", $"sale_id = '{saleId}'"));
        Assert.Equal(1, await LedgerCountAsync(rig.SessionId, "SALE_PAYMENT"));
        Assert.True(await OutboxCountAsync("sale.completed") >= 1);
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.completed' ORDER BY occurred_at DESC LIMIT 1");
        Assert.Contains("\"offline_origin\": true", payload);
    }

    [Fact]
    public async Task The_issue_instant_is_corrected_by_the_clock_skew_only_when_it_exceeds_five_minutes()
    {
        var rig = await NewRigAsync();
        var deviceTime = DateTimeOffset.UtcNow.AddMinutes(-30);
        await ExecuteSqlAsync("UPDATE organization.terminals SET clock_skew_ms = 600000 WHERE id = @id", ("id", rig.TerminalId));
        var skewed = Guid.NewGuid();

        await PushAsync(rig, Op(OpIdAt(deviceTime), "sale.completed_offline", SaleDoc(rig, skewed, "OFF-K-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m), deviceTime));

        Assert.Equal(600000L, await ScalarAsync<long>("SELECT clock_skew_ms FROM sales.sales WHERE id = @id", ("id", skewed)));
        Assert.InRange(Math.Abs((await ScalarAsync<DateTime>("SELECT issued_at FROM sales.sales WHERE id = @id", ("id", skewed)) - deviceTime.UtcDateTime.AddMilliseconds(-600000)).TotalSeconds), 0, 1);

        await ExecuteSqlAsync("UPDATE organization.terminals SET clock_skew_ms = -120000 WHERE id = @id", ("id", rig.TerminalId));
        var small = Guid.NewGuid();
        await PushAsync(rig, Op(OpIdAt(deviceTime.AddSeconds(5)), "sale.completed_offline", SaleDoc(rig, small, "OFF-K-2", [SaleLine(rig.Product, 1000m, 1m)], 1000m), deviceTime));

        Assert.Null(await ScalarAsync<long?>("SELECT clock_skew_ms FROM sales.sales WHERE id = @id", ("id", small)));
        Assert.InRange(Math.Abs((await ScalarAsync<DateTime>("SELECT issued_at FROM sales.sales WHERE id = @id", ("id", small)) - deviceTime.UtcDateTime).TotalSeconds), 0, 1);
    }

    [Fact]
    public async Task A_block_number_is_consumed_once_and_the_last_one_exhausts_the_block()
    {
        var rig = await NewRigAsync();
        var block = await ReserveBlockAsync(rig);
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var inRange = SimpleSaleOp(rig, OpIdAt(start), TicketOf(block.Prefix, block.From), blockId: block.Id);
        var reused = SimpleSaleOp(rig, OpIdAt(start.AddSeconds(1)), TicketOf(block.Prefix, block.From), blockId: block.Id);
        var outside = SimpleSaleOp(rig, OpIdAt(start.AddSeconds(2)), TicketOf(block.Prefix, block.To + 5), blockId: block.Id);
        var unknownBlock = SimpleSaleOp(rig, OpIdAt(start.AddSeconds(3)), TicketOf(block.Prefix, block.From + 1), blockId: Guid.NewGuid());
        var last = SimpleSaleOp(rig, OpIdAt(start.AddSeconds(4)), TicketOf(block.Prefix, block.To), blockId: block.Id);

        var response = await PushAsync(rig, inRange, reused, outside, unknownBlock, last);

        Assert.Equal(new[] { "APPLIED", "REJECTED", "REJECTED", "REJECTED", "APPLIED" }, Enumerable.Range(0, 5).Select(index => StatusOf(response, index)).ToArray());
        Assert.Equal("TICKET_NUMBER_INVALID", ErrorCodeOf(response, 1));
        Assert.Equal("TICKET_NUMBER_INVALID", ErrorCodeOf(response, 2));
        Assert.Equal("TICKET_NUMBER_INVALID", ErrorCodeOf(response, 3));
        Assert.Equal(response["results"]![0]!["server_ticket_number"]!.GetValue<string>(), TicketOf(block.Prefix, block.From));
        Assert.Equal(2, await SalesCountAsync());
        Assert.NotNull(await ScalarAsync<DateTime?>("SELECT exhausted_at FROM organization.ticket_number_blocks WHERE id = @id", ("id", block.Id)));
    }

    [Fact]
    public async Task A_provisional_number_receives_the_next_consecutive_number_of_the_register()
    {
        var rig = await NewRigAsync();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var saleId = Guid.NewGuid();

        var response = await PushAsync(
            rig,
            Op(OpIdAt(start), "sale.completed_offline", SaleDoc(rig, saleId, $"OFF-{rig.TerminalId:N}-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m)),
            Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", SaleDoc(rig, Guid.NewGuid(), $"OFF-{rig.TerminalId:N}-2", [SaleLine(rig.Product, 1000m, 1m)], 1000m)));

        var first = response["results"]![0]!["server_ticket_number"]!.GetValue<string>();
        var second = response["results"]![1]!["server_ticket_number"]!.GetValue<string>();
        Assert.DoesNotContain("OFF-", first);
        Assert.NotEqual(first, second);
        Assert.Equal(first, await ScalarAsync<string>("SELECT ticket_number FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal($"OFF-{rig.TerminalId:N}-1", await ScalarAsync<string>("SELECT provisional_ticket_number FROM sales.sales WHERE id = @id", ("id", saleId)));
    }

    [Fact]
    public async Task A_ticket_number_that_is_neither_from_a_block_nor_provisional_is_rejected()
    {
        var rig = await NewRigAsync();

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "T-123"));

        Assert.Equal("TICKET_NUMBER_INVALID", ErrorCodeOf(response, 0));
    }

    // ----- stock, totals, coupons ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_over_the_stock_is_applied_with_offline_origin_and_leaves_a_discrepancy()
    {
        var rig = await NewRigAsync();
        var tracked = await TrackedProductAsync("Escaso", "3500.0000", "1");
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-N-1", [SaleLine(tracked.Product, 3500m, 3m)], 10500m)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(-2m, await StockAsync(tracked.BranchId, tracked.Product.VariantId));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM inventory.stock_discrepancies WHERE sale_id = @s", ("s", saleId)));
        Assert.True(await ScalarAsync<bool>("SELECT offline_origin FROM inventory.stock_movements WHERE variant_id = @v AND type = 'SALE'", ("v", tracked.Product.VariantId)));
    }

    [Fact]
    public async Task A_total_that_differs_from_the_recalculation_is_applied_and_opens_a_totals_mismatch()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19);
        var profile = await CreateTaxProfileAsync(admin, "General", [rate["id"]!.GetValue<Guid>()]);
        var taxed = await PlainProductAsync("Gravado", "1000.0000", profile["id"]!.GetValue<Guid>());
        var saleId = Guid.NewGuid();

        // The terminal did not know the tax: it charged 1000 where the server computes 1190.
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-M-1", [SaleLine(taxed, 1000m, 1m)], 1000m)));

        Assert.Equal("CONFLICT", StatusOf(response, 0));
        var conflictId = response["results"]![0]!["conflict_id"]!.GetValue<Guid>();
        Assert.Equal(1000m, await ScalarAsync<decimal>("SELECT total FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal("TOTALS_MISMATCH", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.NotEqual("0.0000", await ScalarAsync<string>("SELECT server_version->>'tax_total' FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Equal(1, await OutboxCountAsync("sync.conflict_detected"));
    }

    [Fact]
    public async Task A_coupon_beyond_its_uses_is_applied_counted_and_opens_a_coupon_overuse()
    {
        var rig = await NewRigAsync("10000.0000");
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "UNICO", "AMOUNT", "1000", new { max_uses = 1 });
        var start = DateTimeOffset.UtcNow.AddMinutes(-4);
        object Discounted(Guid id, string ticket) => SaleDoc(
            rig,
            id,
            ticket,
            [new { id = Guid.NewGuid(), variant_id = rig.Product.VariantId, quantity = "1.000", unit_price = M(10000), gross_amount = M(10000), discount_amount = M(0), document_discount_share = M(1000), net_amount = M(9000), tax_amount = M(0), total = M(9000), taxes = Array.Empty<object>() }],
            9000m,
            couponCode: "UNICO",
            documentDiscount: new { type = "AMOUNT", value = M(1000) },
            subtotal: 9000m,
            discount: 1000m);

        var response = await PushAsync(rig, Op(OpIdAt(start), "sale.completed_offline", Discounted(Guid.NewGuid(), "OFF-P-1")), Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", Discounted(Guid.NewGuid(), "OFF-P-2")));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal("CONFLICT", StatusOf(response, 1));
        Assert.Equal(2, await CountAsync("sales.coupon_redemptions", "released_at IS NULL"));
        var conflictId = response["results"]![1]!["conflict_id"]!.GetValue<Guid>();
        Assert.Equal("COUPON_OVERUSE", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Equal(2, await SalesCountAsync());
    }

    // ----- customers (RN-10 and OFF-03 policy) --------------------------------------------------------------------------------

    [Fact]
    public async Task A_customer_with_the_document_of_an_existing_one_merges_and_a_later_sale_resolves_through_the_alias()
    {
        var rig = await NewRigAsync();
        var existing = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Existente", document_type = "CC", document_number = "555123" }, Json);
        var existingId = IdOf(await OkAsync(existing, HttpStatusCode.Created));
        var clientId = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddMinutes(-5);
        var saleId = Guid.NewGuid();

        var response = await PushAsync(
            rig,
            Op(OpIdAt(start), "customer.created_offline", new { customer = new { id = clientId, name = "Duplicado", document_type = "CC", document_number = "555-123" } }),
            Op(OpIdAt(start.AddSeconds(1)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-L-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m, customerId: clientId)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(existingId, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal("APPLIED", StatusOf(response, 1));
        Assert.Equal(1, await CountAsync("customers.customers", "document_number = '555123'"));
        Assert.Equal(existingId, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", clientId)));
        Assert.Equal(existingId, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(0, await CountAsync("sync.sync_conflicts"));
    }

    [Fact]
    public async Task A_customer_that_only_shares_the_phone_is_created_without_it_and_opens_a_duplicate_conflict()
    {
        var rig = await NewRigAsync();
        await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Dueña del teléfono", phone = "+573001112233" }, Json);
        var clientId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "customer.created_offline", new { customer = new { id = clientId, name = "Otra", phone = "300 111 2233", document_type = "CC", document_number = "777001" } }));

        Assert.Equal("CONFLICT", StatusOf(response, 0));
        Assert.Equal(clientId, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Null(await ScalarAsync<string?>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", clientId)));
        var conflictId = response["results"]![0]!["conflict_id"]!.GetValue<Guid>();
        Assert.Equal("CUSTOMER_DUPLICATE", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
        Assert.Contains("3001112233", await ScalarAsync<string>("SELECT client_version::text FROM sync.sync_conflicts WHERE id = @id", ("id", conflictId)));
    }

    [Fact]
    public async Task A_sale_of_a_customer_that_does_not_exist_is_applied_without_customer_and_opens_a_customer_missing()
    {
        var rig = await NewRigAsync();
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "OFF-Q-1", saleId: saleId, customerId: Guid.NewGuid()));

        Assert.Equal("CONFLICT", StatusOf(response, 0));
        Assert.Equal(Guid.Parse("01930000-0000-7000-8000-00000000c001"), await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal("CUSTOMER_MISSING", await ScalarAsync<string>("SELECT kind FROM sync.sync_conflicts WHERE op_id = @id", ("id", Guid.Parse(response["results"]![0]!["op_id"]!.GetValue<string>()))));
    }

    [Fact]
    public async Task An_invalid_customer_is_rejected_and_a_new_one_is_created_with_its_event()
    {
        var rig = await NewRigAsync();
        var created = Guid.NewGuid();

        var response = await PushAsync(
            rig,
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "customer.created_offline", new { customer = new { id = created, name = "Nueva", email = "nueva@example.com" } }),
            Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "customer.created_offline", new { customer = new { id = Guid.NewGuid(), name = "Mala", email = "no-es-un-correo" } }));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal(created, response["results"]![0]!["document_id"]!.GetValue<Guid>());
        Assert.Equal("CUSTOMER_INVALID", ErrorCodeOf(response, 1));
        Assert.Equal(1, await OutboxCountAsync("customer.created"));
    }

    // ----- cash (RN-9) --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_for_a_closed_session_is_applied_late_and_the_difference_is_recomputed()
    {
        var rig = await NewRigAsync();
        var closed = await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        Assert.Equal(0m, Dec(closed["cash_difference"]));
        var saleId = Guid.NewGuid();

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-Z-1", [SaleLine(rig.Product, 3500m, 1m)], 3500m)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.True(await ScalarAsync<bool>("SELECT late_sync FROM sales.sales WHERE id = @id", ("id", saleId)));
        var admin = await CreateAdminClientAsync();
        var session = await GetSessionAsync(admin, rig.SessionId);
        Assert.Equal(103500m, Dec(session["expected_cash"]));
        Assert.Equal(-3500m, Dec(session["cash_difference"]));
        Assert.Equal(0m, Dec(session["difference_before_late_sync"]));
        Assert.Equal(1, await LedgerCountAsync(rig.SessionId, "SALE_PAYMENT"));
        Assert.Equal(1, await AuditCountAsync("cash.session.late_sync"));
        Assert.Equal(1, await OutboxCountAsync("cash.session_late_synced"));
    }

    [Fact]
    public async Task Late_documents_keep_the_original_difference_and_each_one_is_counted_once()
    {
        var rig = await NewRigAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        var start = DateTimeOffset.UtcNow.AddMinutes(-4);
        var movement = Op(OpIdAt(start.AddSeconds(1)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_OUT", amount = M(1000), reason = "VAULT_DROP", note = "tarde" } });

        var batch = new[] { SimpleSaleOp(rig, OpIdAt(start), "OFF-Y-1"), movement };
        var first = await PushAsync(rig, batch);
        await PushAsync(rig, batch);

        Assert.Equal(new[] { "APPLIED", "APPLIED" }, new[] { StatusOf(first, 0), StatusOf(first, 1) });
        var session = await GetSessionAsync(await CreateAdminClientAsync(), rig.SessionId);
        Assert.Equal(102500m, Dec(session["expected_cash"]));
        Assert.Equal(-2500m, Dec(session["cash_difference"]));
        Assert.Equal(0m, Dec(session["difference_before_late_sync"]));
        Assert.True(await ScalarAsync<bool>("SELECT late_sync FROM cash.cash_movements WHERE NOT is_automatic"));
        Assert.Equal(2, await AuditCountAsync("cash.session.late_sync"));
    }

    [Fact]
    public async Task An_offline_movement_on_an_open_session_is_applied_without_late_sync_and_emits_its_event()
    {
        var rig = await NewRigAsync();

        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_IN", amount = M(25000), reason = "FLOAT_IN", note = "cambio", user_id = rig.Cashier.User.Id } }));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.False(await ScalarAsync<bool>("SELECT late_sync FROM cash.cash_movements WHERE NOT is_automatic"));
        Assert.Equal(1, await OutboxCountAsync("cash.movement_recorded"));
        Assert.Equal(0, await OutboxCountAsync("cash.session_late_synced"));
    }

    [Fact]
    public async Task A_session_that_does_not_exist_or_belongs_to_another_register_is_rejected()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var other = await OkAsync(await PostAsync(admin, "/api/v1/registers", new { branch_id = rig.Cashier.BranchId, code = "C2", name = "Caja C2", ticket_prefix = "B2-", next_ticket_number = 1 }), HttpStatusCode.Created);
        var otherSession = Guid.NewGuid();
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET register_id = @r WHERE id = @id", ("r", IdOf(other)), ("id", rig.SessionId));
        var movement = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = otherSession, type = "CASH_IN", amount = M(1000), reason = "FLOAT_IN" } });

        var response = await PushAsync(rig, movement, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "OFF-W-1"));

        Assert.Equal("CASH_SESSION_INVALID", ErrorCodeOf(response, 0));
        Assert.Equal("CASH_SESSION_INVALID", ErrorCodeOf(response, 1));
        Assert.Equal(0, await SalesCountAsync());
    }

    // ----- stale operations and events (RN-11, RN-13) -------------------------------------------------------------------------

    [Fact]
    public async Task Operations_older_than_72_hours_are_applied_and_the_batch_publishes_and_audits_the_alert()
    {
        var rig = await NewRigAsync();
        var oldest = DateTimeOffset.UtcNow.AddHours(-100);
        var old = SimpleSaleOp(rig, OpIdAt(oldest), "OFF-O-1", createdAt: oldest);
        var older = SimpleSaleOp(rig, OpIdAt(oldest.AddHours(1)), "OFF-O-2", createdAt: oldest.AddHours(1));
        var fresh = SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "OFF-O-3");

        var response = await PushAsync(rig, old, older, fresh);

        Assert.All(Enumerable.Range(0, 3), index => Assert.Equal("APPLIED", StatusOf(response, index)));
        Assert.Equal(1, await OutboxCountAsync("sync.stale_operations_received"));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sync.stale_operations_received'");
        Assert.Contains("\"count\": 2", payload);
        Assert.Equal(1, await AuditCountAsync("sync.stale_operations_received"));
        Assert.Equal(3, await SalesCountAsync());
    }

    [Fact]
    public async Task Every_batch_publishes_the_counts_by_status()
    {
        var rig = await NewRigAsync();
        var start = DateTimeOffset.UtcNow.AddMinutes(-5);
        var good = SimpleSaleOp(rig, OpIdAt(start), "OFF-E-1");
        var bad = Op(OpIdAt(start.AddSeconds(1)), "nope.nope", new { });

        await PushAsync(rig, good, bad);
        await PushAsync(rig, good, bad);

        Assert.Equal(2, await OutboxCountAsync("sync.batch_processed"));
        var payloads = (await ScalarAsync<string>("SELECT string_agg(payload::text, '|' ORDER BY occurred_at) FROM platform.outbox WHERE type = 'sync.batch_processed'"))!;
        Assert.Contains("\"applied\": 1", payloads);
        Assert.Contains("\"rejected\": 1", payloads);
        Assert.Contains("\"duplicate\": 2", payloads);
        Assert.Equal(0, await OutboxCountAsync("sync.stale_operations_received"));
    }

    [Fact]
    public async Task The_new_events_are_in_the_webhook_catalog()
    {
        var catalog = Services.GetRequiredService<OpenPos.Application.Abstractions.Events.IIntegrationEventCatalog>();

        foreach (var type in new[] { "sync.batch_processed", "sync.stale_operations_received", "sync.conflict_detected", "cash.session_late_synced" })
        {
            Assert.Contains(catalog.Types, descriptor => descriptor.Type == type);
        }
    }

    // ----- pull (RN-12) -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pull_returns_the_catalog_and_customers_then_only_what_changed_and_flags_the_bundle()
    {
        var rig = await NewRigAsync();
        var first = await DeviceAsync(HttpMethod.Get, "/api/v1/sync/pull", rig.Token);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var page = await ReadAsync(first);
        Assert.Contains(page["catalog"]!["changed"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == rig.Product.VariantId);
        Assert.True(page["bundle_changed"]!.GetValue<bool>());
        Assert.False(page["has_more"]!.GetValue<bool>());
        Assert.Contains(page["customers"]!.AsArray(), item => item!["is_system"]!.GetValue<bool>());
        var cursor = page["next_cursor"]!.GetValue<string>();

        var quiet = await ReadAsync(await DeviceAsync(HttpMethod.Get, $"/api/v1/sync/pull?since={Uri.EscapeDataString(cursor)}", rig.Token));
        Assert.Empty(quiet["catalog"]!["changed"]!.AsArray());
        Assert.Empty(quiet["customers"]!.AsArray());
        Assert.False(quiet["bundle_changed"]!.GetValue<bool>());

        await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Nuevo en servidor" }, Json);
        var newProduct = await PlainProductAsync("Recién creado", "900.0000");
        await CreateUserAsync("cajero");
        var changed = await ReadAsync(await DeviceAsync(HttpMethod.Get, $"/api/v1/sync/pull?since={Uri.EscapeDataString(quiet["next_cursor"]!.GetValue<string>())}", rig.Token));
        Assert.Contains(changed["catalog"]!["changed"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == newProduct.VariantId);
        Assert.Contains(changed["customers"]!.AsArray(), item => item!["full_name"]!.GetValue<string>() == "Nuevo en servidor");
        Assert.True(changed["bundle_changed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Pull_rejects_a_cursor_it_did_not_issue_and_an_unknown_token()
    {
        var rig = await NewRigAsync();

        var bad = await DeviceAsync(HttpMethod.Get, "/api/v1/sync/pull?since=not-a-cursor", rig.Token);
        var anonymous = await DeviceAsync(HttpMethod.Get, "/api/v1/sync/pull", null);

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(bad));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }
}
