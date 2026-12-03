// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>PAG-01, PAG-02, PAG-05 and INV-02 through <c>POST /sales/{id}/complete</c>.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesCompleteTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    [Fact]
    public async Task Complete_WithMixedPayment_CompletesSaleWithTwoPayments()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Combo", "35700.0000");
        var sale = await SaleOfAsync(till.Client, product);

        var done = await CompleteAsync(till.Client, sale, CashPayment("20000.0000", "20000.0000"), CardPayment("15700.0000"));

        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(2, done["payments"]!.AsArray().Count);
        Assert.Equal(0m, Dec(done["change_total"]));
        Assert.Equal("A-00000001", done["ticket_number"]!.GetValue<string>());
        Assert.Equal($"/api/v1/sales/{IdOf(sale)}/receipt", done["receipt_url"]!.GetValue<string>());
        Assert.Equal("482913", done["payments"]![1]!["reference"]!.GetValue<string>());
        Assert.Equal(100000m + 20000m, await ExpectedViaApiAsync(await CreateAdminClientAsync(), till.SessionId));
        Assert.Equal(1, await OutboxCountAsync("sale.completed"));
        Assert.Equal(2, await OutboxCountAsync("payment.captured"));
    }

    [Fact]
    public async Task Complete_WithBigBill_ReturnsChangeAndRecordsNetCash()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "11900.0000");
        var sale = await SaleOfAsync(till.Client, product);

        var done = await CompleteAsync(till.Client, sale, CashPayment("11900.0000", "50000.0000"));

        Assert.Equal(38100m, Dec(done["change_total"]));
        Assert.Equal(11900m, Dec(done["paid_total"]));
        Assert.Equal(11900m, Dec(done["payments"]![0]!["amount"]));
        Assert.Equal(50000m, Dec(done["payments"]![0]!["tendered_amount"]));
        Assert.Equal(100000m + 11900m, await ExpectedViaApiAsync(await CreateAdminClientAsync(), till.SessionId));
    }

    [Fact]
    public async Task Complete_WhenAmountIsAlsoTheTendered_ComputesChangeFromTendered()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "11900.0000");
        var sale = await SaleOfAsync(till.Client, product);

        var done = await CompleteAsync(till.Client, sale, CashPayment("50000.0000", "50000.0000"));

        Assert.Equal(38100m, Dec(done["change_total"]));
        Assert.Equal(11900m, Dec(done["payments"]![0]!["amount"]));
    }

    [Fact]
    public async Task Complete_WithEmptySale_ReturnsEmptySale()
    {
        var till = await OpenTillAsync();
        var sale = await NewSaleAsync(till.Client);

        var code = await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CashPayment("1000.0000")]), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("EMPTY_SALE", code);
    }

    [Fact]
    public async Task Complete_WithSixPayments_ReturnsTooManyPayments()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var payments = Enumerable.Range(0, 6).Select(_ => CashPayment("1000.0000")).ToArray();
        var code = await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, payments), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("TOO_MANY_PAYMENTS", code);
    }

    [Fact]
    public async Task Complete_WithMissingOrShortReference_ReturnsReferenceRequired()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        Assert.Equal("REFERENCE_REQUIRED", await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CardPayment("6000.0000", null)]), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("REFERENCE_REQUIRED", await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CardPayment("6000.0000", "123")]), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("REFERENCE_REQUIRED", await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CardPayment("6000.0000", "1234567890123")]), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("REFERENCE_REQUIRED", await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [TransferPayment("6000.0000", null)]), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Complete_WithInsufficientPayment_ReturnsPendingAmount()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var response = await TryCompleteAsync(till.Client, sale, [CashPayment("4000.0000")]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("PAYMENT_INSUFFICIENT", body["code"]!.GetValue<string>());
        Assert.Equal("2000.0000", body["pending"]!.GetValue<string>());
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task Complete_WithCardAbovePending_ReturnsNonCashOverpayment()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var code = await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CardPayment("7000.0000")]), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("NON_CASH_OVERPAYMENT", code);
    }

    [Fact]
    public async Task Complete_WithTenderedBelowAmount_ReturnsTenderedLessThanAmount()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var code = await ProblemCodeAsync(await TryCompleteAsync(till.Client, sale, [CashPayment("6000.0000", "5000.0000")]), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("TENDERED_LESS_THAN_AMOUNT", code);
    }

    [Fact]
    public async Task Complete_WithInactivePluginOrUnknownMethod_IsRejected()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        var admin = await CreateAdminClientAsync();
        var plugin = await OkAsync(
            await admin.PostAsJsonAsync("/api/v1/payment-methods", new { code = "wallet", name = "Billetera", kind = "OTHER", plugin_provider = "acme-wallet" }, Json),
            HttpStatusCode.Created);

        var viaPlugin = await TryCompleteAsync(till.Client, sale, [new { id = Guid.CreateVersion7(), method_id = IdOf(plugin), amount = "6000.0000" }]);
        var unknown = await TryCompleteAsync(till.Client, sale, [new { id = Guid.CreateVersion7(), method_id = Guid.NewGuid(), amount = "6000.0000" }]);

        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(viaPlugin, HttpStatusCode.BadRequest));
        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(unknown, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Complete_WithMethodOfAnotherBranch_IsRejected()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        var admin = await CreateAdminClientAsync();
        var scoped = await OkAsync(
            await admin.PostAsJsonAsync("/api/v1/payment-methods", new { code = "elsewhere", name = "Otra sede", kind = "OTHER", branch_ids = new[] { Guid.NewGuid() } }, Json),
            HttpStatusCode.Created);

        var response = await TryCompleteAsync(till.Client, sale, [new { id = Guid.CreateVersion7(), method_id = IdOf(scoped), amount = "6000.0000" }]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Complete_WithTransferProof_AcceptsExistingAssetOnly()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        var asset = await WithScopeAsync(sp => sp.GetRequiredService<IAssetStore>().SaveAsync(new byte[] { 1, 2, 3 }, "image/png"));

        var missing = await TryCompleteAsync(till.Client, sale, [TransferPayment("6000.0000", "TR123456", Guid.NewGuid())]);
        var ok = await OkAsync(await TryCompleteAsync(till.Client, sale, [TransferPayment("6000.0000", "TR123456", asset.Id)]));

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(asset.Id, ok["payments"]![0]!["proof_asset_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Complete_WithCardBrandAndLast4_PersistsAndReturnsThemAndSearchFindsByLast4()
    {
        var till = await OpenTillAsync("supervisor");
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        object card = new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Card, amount = "6000.0000", reference = "482913", card_brand = "VISA", last4 = "4242" };

        var done = await CompleteAsync(till.Client, sale, card);

        Assert.Equal("VISA", done["payments"]![0]!["card_brand"]!.GetValue<string>());
        Assert.Equal("4242", done["payments"]![0]!["last4"]!.GetValue<string>());
        Assert.Equal("VISA", await ScalarAsync<string>("SELECT card_brand FROM sales.payments WHERE sale_id = @id", ("id", IdOf(done))));
        Assert.Equal("4242", await ScalarAsync<string>("SELECT last4 FROM sales.payments WHERE sale_id = @id", ("id", IdOf(done))));
        var byLast4 = await GetOkAsync(till.Client, "/api/v1/sales?reference_last4=4242");
        var byReference = await GetOkAsync(till.Client, "/api/v1/sales?reference_last4=2913");
        Assert.Equal(IdOf(done), byLast4["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(IdOf(done), byReference["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Empty((await GetOkAsync(till.Client, "/api/v1/sales?reference_last4=0000"))["data"]!.AsArray());
    }

    [Theory]
    [InlineData("123", "VISA", "payments[0].last4")]
    [InlineData("12a4", "VISA", "payments[0].last4")]
    [InlineData("4242", "BITCOIN", "payments[0].card_brand")]
    public async Task Complete_WithInvalidCardBrandOrLast4_IsRejected(string last4, string brand, string field)
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        object card = new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Card, amount = "6000.0000", reference = "482913", card_brand = brand, last4 };

        var response = await TryCompleteAsync(till.Client, sale, [card]);

        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(response, HttpStatusCode.BadRequest));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Contains(field, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Complete_WithCardBrandOnACashPayment_IsRejectedAndLast4DoesNotTripThePanFilter()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        object cash = new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Cash, amount = "6000.0000", card_brand = "VISA" };
        object ok = new { id = Guid.CreateVersion7(), method_id = PaymentMethodIds.Card, amount = "6000.0000", reference = "482913", last4 = "1111" };

        var rejected = await TryCompleteAsync(till.Client, sale, [cash]);
        var done = await OkAsync(await TryCompleteAsync(till.Client, sale, [ok]));

        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(rejected, HttpStatusCode.BadRequest));
        Assert.Contains("payments[0].card_brand", await rejected.Content.ReadAsStringAsync());
        Assert.Equal("1111", done["payments"]![0]!["last4"]!.GetValue<string>());
        Assert.Null(done["payments"]![0]!["card_brand"]);
    }

    [Fact]
    public async Task Complete_WithPanInReferenceOrNote_RejectsAndNeverStoresIt()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var inReference = await TryCompleteAsync(till.Client, sale, [CardPayment("6000.0000", "4111111111111111")]);
        var inNote = await TryCompleteAsync(till.Client, sale, [CashPayment("6000.0000")], note: "tarjeta 4111 1111 1111 1111");

        Assert.Equal("SENSITIVE_DATA_REJECTED", await ProblemCodeAsync(inReference, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("SENSITIVE_DATA_REJECTED", await ProblemCodeAsync(inNote, HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Equal(0, await CountAsync("sales.sales", "note LIKE '%4111%'"));
        Assert.Equal(0, await CountAsync("platform.audit_log", "after::text LIKE '%4111111111111111%'"));
        Assert.Equal(0, await CountAsync("platform.outbox", "payload::text LIKE '%4111111111111111%'"));
        Assert.Equal(0, await CountAsync("platform.idempotency_keys k", "k::text LIKE '%4111111111111111%'"));
    }

    [Fact]
    public async Task Complete_WhenRetriedWithTheSameKey_ReturnsTheSameSaleWithoutDuplicates()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        var key = Guid.NewGuid().ToString();
        var payments = new[] { CashPayment("6000.0000") };

        var first = await OkAsync(await TryCompleteAsync(till.Client, sale, payments, key));
        var retry = await OkAsync(await TryCompleteAsync(till.Client, sale, payments, key));

        Assert.Equal(first["ticket_number"]!.GetValue<string>(), retry["ticket_number"]!.GetValue<string>());
        Assert.Equal(1, await CountAsync("sales.payments"));
        Assert.Equal(1, await OutboxCountAsync("sale.completed"));
        Assert.Equal(1, await CountAsync("cash.cash_session_entries", "type = 'SALE_PAYMENT'"));
    }

    [Fact]
    public async Task Complete_WithStaleVersion_ReturnsVersionMismatch()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));

        var response = await TryCompleteAsync(till.Client, sale, [CashPayment("6000.0000")], version: VersionOf(sale) + 5);

        Assert.Equal("VERSION_MISMATCH", await ProblemCodeAsync(response, HttpStatusCode.PreconditionFailed));
    }

    [Fact]
    public async Task Complete_WithCashRoundingIncrement_StoresAdjustmentOnlyForCash()
    {
        var till = await OpenTillAsync();
        await SetBusinessAsync(new { cash_rounding_increment = "50.0000" });
        var product = await PlainProductAsync("Dulce", "1030.0000");

        var cashSale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1050.0000"));
        var cardSale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CardPayment("1030.0000"));

        Assert.Equal(20m, Dec(cashSale["rounding_adjustment"]));
        Assert.Equal(1050m, Dec(cashSale["paid_total"]));
        Assert.Equal(0m, Dec(cardSale["rounding_adjustment"]));
    }

    [Fact]
    public async Task Complete_WithMixedPaymentAndRounding_RoundsOnlyTheCashPortion()
    {
        var till = await OpenTillAsync();
        await SetBusinessAsync(new { cash_rounding_increment = "100.0000" });
        var product = await PlainProductAsync("Combo", "10030.0000");

        var done = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CardPayment("5010.0000"), CashPayment("5000.0000"));

        Assert.Equal(-20m, Dec(done["rounding_adjustment"]));
        Assert.Equal(10010m, Dec(done["paid_total"]));
    }

    [Fact]
    public async Task Complete_WhenSaleCompleted_LocksTheBaseCurrency()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        await CompleteAsync(till.Client, sale, CashPayment("6000.0000"));

        var admin = await CreateAdminClientAsync();
        var current = await admin.GetAsync("/api/v1/settings/business");
        var response = await PatchAsync(admin, "/api/v1/settings/business", new { base_currency = "USD" }, ETagOf(current));

        Assert.Equal("CURRENCY_LOCKED", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Complete_WithTrackedProduct_DiscountsStockAndLinksTheMovementToTheSale()
    {
        var till = await OpenTillAsync();
        var (product, branchId, _) = await TrackedProductAsync("Gaseosa", "3500.0000", "10");
        var sale = await SaleOfAsync(till.Client, product, "2");

        var done = await CompleteAsync(till.Client, sale, CashPayment("7000.0000"));

        Assert.Equal(8m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", $"type = 'SALE' AND source_type = 'SALE' AND source_id = '{IdOf(done)}' AND quantity = -2"));
        Assert.Equal(1000m, await ScalarAsync<decimal>("SELECT unit_cost_snapshot FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(done))));
    }

    [Fact]
    public async Task Complete_WithInsufficientStock_RejectsAndConsumesNoTicketNumber()
    {
        var till = await OpenTillAsync();
        var (product, branchId, _) = await TrackedProductAsync("Gaseosa", "3500.0000", "1");
        var big = await SaleOfAsync(till.Client, product, "3");

        var response = await TryCompleteAsync(till.Client, big, [CashPayment("10500.0000")]);
        var small = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product, "1"), CashPayment("3500.0000"));

        Assert.Equal("INSUFFICIENT_STOCK", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
        Assert.Equal("A-00000001", small["ticket_number"]!.GetValue<string>());
        Assert.Equal(0m, await StockAsync(branchId, product.VariantId));
    }

    [Fact]
    public async Task Complete_AfterStartClosing_ReturnsCashSessionClosed()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "6000.0000"));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);

        var response = await TryCompleteAsync(till.Client, sale, [CashPayment("6000.0000")]);

        Assert.Equal("CASH_SESSION_CLOSED", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Complete_WithFaultAfterTheStockMovements_PersistsNothing()
    {
        var till = await OpenTillAsync();
        var (product, branchId, _) = await TrackedProductAsync("Gaseosa", "3500.0000", "10");
        var sale = await SaleOfAsync(till.Client, product, "2");
        var outboxBefore = await CountAsync("platform.outbox");
        Services.GetRequiredService<FaultInjector>().FailNextPaymentRecording = true;

        var response = await TryCompleteAsync(till.Client, sale, [CashPayment("7000.0000")]);
        Services.GetRequiredService<FaultInjector>().FailNextPaymentRecording = false;

        Assert.True(response.StatusCode >= HttpStatusCode.InternalServerError, response.StatusCode.ToString());
        Assert.Equal(10m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(0, await CountAsync("inventory.stock_movements", "type = 'SALE'"));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Equal(outboxBefore, await CountAsync("platform.outbox"));
        var retry = await CompleteAsync(till.Client, await GetSaleAsync(till.Client, sale), CashPayment("7000.0000"));
        Assert.Equal("A-00000001", retry["ticket_number"]!.GetValue<string>());
    }

    [Fact]
    public async Task Complete_WithTwoRegistersAndOneUnit_ExactlyOneWins()
    {
        var first = await OpenTillAsync();
        var (product, branchId, admin) = await TrackedProductAsync("Ultima", "3500.0000", "1");
        var second = await SecondTillAsync(admin, first.BranchId);
        var saleA = await SaleOfAsync(first.Client, product);
        var saleB = await SaleOfAsync(second.Client, product);

        var results = await Task.WhenAll(
            TryCompleteAsync(first.Client, saleA, [CashPayment("3500.0000")]),
            TryCompleteAsync(second.Client, saleB, [CashPayment("3500.0000")]));

        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.OK));
        var loser = results.Single(response => response.StatusCode != HttpStatusCode.OK);
        Assert.Equal("INSUFFICIENT_STOCK", await ProblemCodeAsync(loser, HttpStatusCode.Conflict));
        Assert.Equal(0m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(1, await CountAsync("sales.sales", "ticket_number IS NOT NULL"));
    }

    [Fact]
    public async Task Complete_With50ParallelSalesOnOneRegister_NumbersThemWithoutGaps()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "1000.0000");
        var sales = new List<JsonNode>();
        for (var i = 0; i < 50; i++)
        {
            sales.Add(await SaleOfAsync(till.Client, product));
        }

        var results = await Task.WhenAll(sales.Select(sale => TryCompleteAsync(till.Client, sale, [CashPayment("1000.0000")])));

        Assert.All(results, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var numbers = (await Task.WhenAll(results.Select(ReadAsync))).Select(body => long.Parse(body["ticket_number"]!.GetValue<string>()[2..])).Order().ToArray();
        Assert.Equal(Enumerable.Range(1, 50).Select(n => (long)n), numbers);
    }

    /// <summary>A second till on another register of the same branch.</summary>
    private async Task<Till> SecondTillAsync(HttpClient admin, Guid branchId)
    {
        var registerId = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            "INSERT INTO organization.registers (id, branch_id, code, name, ticket_prefix, next_ticket_number, status, created_at, updated_at, version) VALUES (@id, @b, 'C2', 'Caja 2', 'B-', 1, 'ACTIVE', now(), now(), 1)",
            ("id", registerId),
            ("b", branchId));
        var (terminalId, deviceToken) = await PairTerminalAsync(admin, registerId);
        var user = await CreateUserAsync("cajero");
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());
        var session = await OpenAsync(client, registerId);
        return new Till(client, user, terminalId, branchId, registerId, IdOf(session));
    }

    [Fact]
    public async Task Complete_AroundMidnightOfTheNewYear_PricesEachSaleWithTheRateOfItsLocalDate()
    {
        var admin = await CreateAdminClientAsync();
        var old = await CreateTaxRateAsync(admin, "IVA", 19, to: "2026-12-31");
        var next = await CreateTaxRateAsync(admin, "IVA", 20, from: "2027-01-01");
        var profile = await CreateTaxProfileAsync(admin, "General", [old["id"]!.GetValue<Guid>(), next["id"]!.GetValue<Guid>()]);
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Cuaderno", "12000.0000", profile["id"]!.GetValue<Guid>());

        // Bogota is UTC-5: 2026-12-31 23:55 local is 04:55 UTC of the next day and 2027-01-01 00:05 local is 05:05 UTC (CFG-05 Gherkin 2).
        Clock.Advance(new DateTimeOffset(2027, 1, 1, 4, 55, 0, TimeSpan.Zero) - Clock.UtcNow);
        var beforeMidnight = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("12000.0000"));
        Clock.Advance(TimeSpan.FromMinutes(10));
        var afterMidnight = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("12000.0000"));

        Assert.Equal(19m, Dec(beforeMidnight["lines"]![0]!["taxes"]![0]!["rate"]));
        Assert.Equal(20m, Dec(afterMidnight["lines"]![0]!["taxes"]![0]!["rate"]));
        Assert.Equal(2000m, Dec(afterMidnight["lines"]![0]!["tax_amount"]));
        Assert.Equal(1916m, Dec(beforeMidnight["lines"]![0]!["tax_amount"]));
        Assert.Equal(20m, await ScalarAsync<decimal>("SELECT t.rate FROM sales.sale_line_taxes t JOIN sales.sale_lines l ON l.id = t.sale_line_id WHERE l.sale_id = @id", ("id", IdOf(afterMidnight))));
    }
}
