// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-04: customer credit accounts ("fiado"), STORE_CREDIT sales, their reversal and the payments ("abonos") in the cash session.</summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerCreditTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private async Task<Guid> StoreCreditMethodAsync(HttpClient admin) =>
        IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "fiado", name = "Fiado", kind = "STORE_CREDIT", requires_reference = false, sort_order = 9 }));

    private async Task<JsonNode> NewCustomerAsync(HttpClient admin, string name = "Ana Perez") =>
        await CreatedAsync(admin, "/api/v1/customers", new { full_name = name, type = "PERSON" });

    private async Task<Guid> CustomerWithCreditAsync(HttpClient admin, string limit, string? owes = null, string name = "Ana Perez")
    {
        var customer = await NewCustomerAsync(admin, name);
        var id = IdOf(customer);
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{id}/credit", customer["version"]!.GetValue<int>(), new { enabled = true, limit }));
        if (owes is not null)
        {
            await OkAsync(await PostAsync(admin, $"/api/v1/customers/{id}/credit/adjustments", new { amount = owes, reason = "Saldo inicial" }), HttpStatusCode.Created);
        }

        return id;
    }

    private static object StoreCreditPayment(Guid methodId, string amount) => new { id = Guid.CreateVersion7(), method_id = methodId, amount };

    private async Task<JsonNode> SaleForAsync(HttpClient client, Product product, Guid customerId, string quantity = "1")
    {
        var sale = await NewSaleAsync(client, extra: new { customer_id = customerId });
        return await AddAsync(client, sale, product, quantity);
    }

    private Task<HttpResponseMessage> PayAsync(HttpClient client, Guid customerId, object body, string? key = null) =>
        PostAsync(client, $"/api/v1/customers/{customerId}/credit/payments", body, null, key ?? Guid.NewGuid().ToString());

    private async Task<decimal> BalanceAsync(HttpClient client, Guid customerId) => Dec((await GetOkAsync(client, $"/api/v1/customers/{customerId}/credit"))["balance"]);

    [Fact]
    public async Task StoreCreditSale_WithinTheLimit_CompletesAndRaisesTheBalance()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "300000.0000");
        var product = await PlainProductAsync("Mercado", "150000.0000");
        var sale = await SaleForAsync(till.Client, product, customer);

        var done = await CompleteAsync(till.Client, sale, StoreCreditPayment(method, "150000.0000"));

        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(450000m, await BalanceAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_credit_entries", "type = 'CHARGE'"));
        Assert.Equal(1, await OutboxCountAsync("customer.credit_charged"));
        Assert.Equal(100000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task StoreCreditSale_AboveTheLimit_ReturnsCreditLimitExceededWithTheAvailableAmount()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "450000.0000");
        var product = await PlainProductAsync("Mercado", "100000.0000");
        var sale = await SaleForAsync(till.Client, product, customer);

        var response = await TryCompleteAsync(till.Client, sale, [StoreCreditPayment(method, "100000.0000")]);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("CREDIT_LIMIT_EXCEEDED", problem["code"]!.GetValue<string>());
        Assert.Equal("50000.0000", problem["available"]!.GetValue<string>());
        Assert.Equal(450000m, await BalanceAsync(admin, customer));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
        Assert.Equal(0, await CountAsync("sales.payments"));
    }

    [Fact]
    public async Task StoreCreditSale_WithoutACustomer_ReturnsCustomerRequired()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"));

        var response = await TryCompleteAsync(till.Client, sale, [StoreCreditPayment(method, "10000.0000")]);

        Assert.Equal("CUSTOMER_REQUIRED", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task StoreCreditSale_WhenCreditIsNotEnabled_ReturnsCreditNotAllowed()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = IdOf(await NewCustomerAsync(admin));
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer);

        var response = await TryCompleteAsync(till.Client, sale, [StoreCreditPayment(method, "10000.0000")]);

        Assert.Equal("CREDIT_NOT_ALLOWED", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task StoreCreditSale_ForMoreThanThePendingAmount_IsRejected()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000");
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer);

        var response = await TryCompleteAsync(till.Client, sale, [StoreCreditPayment(method, "20000.0000")]);

        Assert.Equal("NON_CASH_OVERPAYMENT", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0m, await BalanceAsync(admin, customer));
    }

    [Fact]
    public async Task StoreCreditSale_MixedWithCash_ChargesOnlyTheCreditPart()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000");
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "50000.0000"), customer);

        await CompleteAsync(till.Client, sale, CashPayment("20000.0000", "20000.0000"), StoreCreditPayment(method, "30000.0000"));

        Assert.Equal(30000m, await BalanceAsync(admin, customer));
        Assert.Equal(120000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task TwoSimultaneousStoreCreditSales_ThatTogetherExceedTheLimit_AcceptOnlyOne()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "100000.0000");
        var product = await PlainProductAsync("Mercado", "60000.0000");
        var first = await SaleForAsync(till.Client, product, customer);
        var second = await SaleForAsync(till.Client, product, customer);

        var responses = await Task.WhenAll(
            TryCompleteAsync(till.Client, first, [StoreCreditPayment(method, "60000.0000")]),
            TryCompleteAsync(till.Client, second, [StoreCreditPayment(method, "60000.0000")]));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        var rejected = responses.Single(response => response.StatusCode != HttpStatusCode.OK);
        Assert.Equal("CREDIT_LIMIT_EXCEEDED", await ProblemCodeAsync(rejected, HttpStatusCode.Conflict));
        Assert.Equal(60000m, await BalanceAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_credit_entries", "type = 'CHARGE'"));
    }

    [Fact]
    public async Task Void_OfAStoreCreditSale_ReversesTheChargeInTheSameTransaction()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var supervisor = await CreateSupervisorClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "100000.0000");
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "40000.0000"), customer);
        var done = await CompleteAsync(till.Client, sale, StoreCreditPayment(method, "40000.0000"));
        Assert.Equal(140000m, await BalanceAsync(admin, customer));
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");

        var voided = await OkAsync(await TryVoidAsync(till.Client, done, overrideToken: token));

        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(100000m, await BalanceAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_credit_entries", "type = 'REVERSAL'"));
        var entries = (await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit"))["entries"]!.AsArray();
        Assert.Equal(new[] { "REVERSAL", "CHARGE", "ADJUSTMENT" }, entries.Select(entry => entry!["type"]!.GetValue<string>()));
        Assert.Equal(100000m, Dec(entries[0]!["balance_after"]));
        Assert.Equal(0, await CountAsync("cash.cash_session_entries", "type = 'SALE_REFUND'"));
    }

    [Fact]
    public async Task Receipt_OfAStoreCreditSale_ShowsThePendingBalance()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "300000.0000");
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "150000.0000"), customer);
        var done = await CompleteAsync(till.Client, sale, StoreCreditPayment(method, "150000.0000"));
        await OkAsync(await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Cash, amount = "50000.0000" }), HttpStatusCode.Created);
        Assert.Equal(400000m, await BalanceAsync(admin, customer));

        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(done)}/receipt");

        Assert.Equal(450000m, Dec(receipt["credit_balance"]));
        var plain = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, await PlainProductAsync("Otro", "1000.0000")), CashPayment("1000.0000"));
        Assert.Null((await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(plain)}/receipt"))["credit_balance"]);
    }

    [Fact]
    public async Task Anonymize_WithACreditBalance_IsRefusedUntilItIsSettled()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "1000.0000");

        var refused = await admin.PostAsync($"/api/v1/customers/{customer}/anonymize", null);

        Assert.Equal((HttpStatusCode.Conflict, "CREDIT_BALANCE_OUTSTANDING"), await FailureAsync(refused));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @i", ("i", customer)));
        await OkAsync(await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Cash, amount = "1000.0000" }), HttpStatusCode.Created);
        Assert.Equal(0m, await BalanceAsync(admin, customer));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{customer}/anonymize", null)).StatusCode);
        Assert.Equal("ANONYMIZED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @i", ("i", customer)));
    }

    [Fact]
    public async Task Payment_InCash_LowersTheBalanceRaisesTheExpectedCashAndAppearsInTheClosing()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "450000.0000");

        var response = await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Cash, amount = "200000.0000", note = "Abono de la semana" });

        var body = await OkAsync(response, HttpStatusCode.Created);
        Assert.Equal(250000m, Dec(body["balance"]));
        Assert.Equal(250000m, Dec(body["entry"]!["balance_after"]));
        Assert.Equal("PAYMENT", body["entry"]!["type"]!.GetValue<string>());
        Assert.Equal(till.SessionId, body["entry"]!["cash_session_id"]!.GetValue<Guid>());
        Assert.Equal(250000m, await BalanceAsync(admin, customer));
        Assert.Equal(300000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(1, await LedgerCountAsync(till.SessionId, "CUSTOMER_CREDIT_PAYMENT"));
        Assert.Equal(1, await OutboxCountAsync("customer.credit_payment_recorded"));
        Assert.Equal(1, await AuditCountAsync("customers.credit.payment_recorded"));
        var summary = (await GetSessionAsync(admin, till.SessionId))["summary"]!;
        Assert.Equal(200000m, Dec(summary["customer_credit_payments"]));

        await StartClosingAsync(till.Client, till.SessionId);
        await DeclareAsync(till.Client, till.SessionId, "300000.0000", floatLeft: "50000.0000");
        await OkAsync(await CloseAsync(till.Client, till.SessionId));
        var report = await GetOkAsync(till.Client, $"/api/v1/cash-sessions/{till.SessionId}/z-report");
        Assert.Equal(200000m, Dec(report["cash"]!["customer_credit_payments"]));
        Assert.Equal(300000m, Dec(report["cash"]!["expected_cash"]));
    }

    [Fact]
    public async Task Payment_ByTransfer_DoesNotTouchTheExpectedCash()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "100000.0000");

        await OkAsync(await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Transfer, amount = "40000.0000", reference = "TR123456" }), HttpStatusCode.Created);

        Assert.Equal(60000m, await BalanceAsync(admin, customer));
        Assert.Equal(100000m, await ExpectedViaApiAsync(admin, till.SessionId));
        var methods = (await GetSessionAsync(admin, till.SessionId))["method_totals"]!.AsArray();
        Assert.Equal(40000m, Dec(methods.Single(method => method!["method_id"]!.GetValue<Guid>() == PaymentMethodIds.Transfer)!["expected_amount"]));
    }

    [Fact]
    public async Task Payment_Retried_WithTheSameIdempotencyKey_IsRecordedOnce()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "100000.0000");
        var key = Guid.NewGuid().ToString();
        var body = new { method_id = PaymentMethodIds.Cash, amount = "30000.0000" };

        var first = await OkAsync(await PayAsync(till.Client, customer, body, key), HttpStatusCode.Created);
        var retry = await OkAsync(await PayAsync(till.Client, customer, body, key), HttpStatusCode.Created);

        Assert.Equal(first["entry"]!["id"]!.GetValue<Guid>(), retry["entry"]!["id"]!.GetValue<Guid>());
        Assert.Equal(70000m, await BalanceAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_credit_entries", "type = 'PAYMENT'"));
        Assert.Equal(1, await LedgerCountAsync(till.SessionId, "CUSTOMER_CREDIT_PAYMENT"));
    }

    [Fact]
    public async Task Payment_AboveTheBalance_ReturnsCreditOverpayment()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "10000.0000");

        var response = await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Cash, amount = "10000.0001" });

        Assert.Equal("CREDIT_OVERPAYMENT", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal(10000m, await BalanceAsync(admin, customer));
        Assert.Equal(0, await LedgerCountAsync(till.SessionId, "CUSTOMER_CREDIT_PAYMENT"));
    }

    [Fact]
    public async Task Payment_WithAStoreCreditMethod_IsRejected()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "10000.0000");

        var response = await PayAsync(till.Client, customer, new { method_id = method, amount = "1000.0000" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Payment_WithoutAnOpenCashSession_IsRejected()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "10000.0000");
        var noTerminal = CreateAuthenticatedClient("customers.credit.payment", "customers.read");

        var (_, code) = await FailureAsync(await PayAsync(noTerminal, customer, new { method_id = PaymentMethodIds.Cash, amount = "1000.0000" }));

        Assert.Equal("NO_OPEN_CASH_SESSION", code);
    }

    [Fact]
    public async Task Payment_WithoutThePermission_IsForbidden()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "10000.0000");
        var reader = CreateAuthenticatedClient("customers.read");

        Assert.Equal(HttpStatusCode.Forbidden, (await PayAsync(reader, customer, new { method_id = PaymentMethodIds.Cash, amount = "1000.0000" })).StatusCode);
        Assert.Equal(10000m, await BalanceAsync(admin, customer));
        Assert.NotNull(till);
    }

    [Fact]
    public async Task SystemCustomer_CannotHaveCreditOrReceivePayments()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var system = CustomerIds.ConsumidorFinal;
        var current = await GetOkAsync(admin, $"/api/v1/customers/{system}");

        var put = await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{system}/credit", current["version"]!.GetValue<int>(), new { enabled = true, limit = "1000.0000" });
        var pay = await PayAsync(till.Client, system, new { method_id = PaymentMethodIds.Cash, amount = "1000.0000" });
        var adjust = await PostAsync(admin, $"/api/v1/customers/{system}/credit/adjustments", new { amount = "1000.0000", reason = "x" });

        Assert.Equal("CREDIT_NOT_ALLOWED", await ProblemCodeAsync(put, HttpStatusCode.Conflict));
        Assert.Equal("CREDIT_NOT_ALLOWED", await ProblemCodeAsync(pay, HttpStatusCode.Conflict));
        Assert.Equal("CREDIT_NOT_ALLOWED", await ProblemCodeAsync(adjust, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Adjustment_WithThePermission_WritesTheLineAuditsAndPublishes()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "100000.0000");

        var body = await OkAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/credit/adjustments", new { amount = "-25000.0000", reason = "Descuento por pronto pago" }), HttpStatusCode.Created);

        Assert.Equal(75000m, Dec(body["balance"]));
        Assert.Equal("ADJUSTMENT", body["entry"]!["type"]!.GetValue<string>());
        Assert.Equal(-25000m, Dec(body["entry"]!["amount"]));
        Assert.Equal(2, await AuditCountAsync("customers.credit.adjusted"));
        Assert.Equal(2, await OutboxCountAsync("customer.credit_adjusted"));
    }

    [Fact]
    public async Task Adjustment_WithoutThePermission_IsForbiddenAndWithoutReasonIsInvalid()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000");
        var cashier = await CreateCashierClientAsync();

        var denied = await PostAsync(cashier.Client, $"/api/v1/customers/{customer}/credit/adjustments", new { amount = "1000.0000", reason = "x" });
        var noReason = await PostAsync(admin, $"/api/v1/customers/{customer}/credit/adjustments", new { amount = "1000.0000" });

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(0m, await BalanceAsync(admin, customer));
    }

    [Fact]
    public async Task CreditSettings_AreAuditedWithTheirPreviousValueAndNeedIfMatch()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        var id = IdOf(customer);
        var version = customer["version"]!.GetValue<int>();

        var updated = await OkAsync(await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{id}/credit", version, new { enabled = true, limit = "200000.0000" }));
        var stale = await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{id}/credit", version, new { enabled = true, limit = "300000.0000" });
        var missing = await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{id}/credit", 0, new { enabled = true, limit = "300000.0000" }, withIfMatch: false);
        var negative = await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{id}/credit", updated["version"]!.GetValue<int>(), new { enabled = true, limit = "-1.0000" });

        Assert.True(updated["enabled"]!.GetValue<bool>());
        Assert.Equal(200000m, Dec(updated["available"]));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        var audit = await ScalarAsync<string>("SELECT before::text || after::text FROM platform.audit_log WHERE action = 'customers.credit.settings_changed'");
        Assert.Contains("200000.0000", audit);
        Assert.Contains("\"enabled\":false", audit);
        var read = await GetOkAsync(admin, $"/api/v1/customers/{id}");
        Assert.True(read["credit_enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Settings_WithoutThePermission_AreForbidden()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        var cashier = await CreateCashierClientAsync();

        var response = await SendVersionedAsync(cashier.Client, HttpMethod.Put, $"/api/v1/customers/{IdOf(customer)}/credit", 1, new { enabled = true, limit = "1000.0000" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreditAccount_ListsEntriesNewestFirstWithCursorPagination()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "900000.0000");
        for (var i = 1; i <= 3; i++)
        {
            await OkAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/credit/adjustments", new { amount = $"{i}000.0000", reason = $"Ajuste {i}" }), HttpStatusCode.Created);
        }

        var first = await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit?limit=2");
        var second = await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit?limit=2&cursor={Uri.EscapeDataString(first["next_cursor"]!.GetValue<string>())}");

        Assert.Equal(6000m, Dec(first["balance"]));
        Assert.Equal(894000m, Dec(first["available"]));
        Assert.Equal(new[] { "Ajuste 3", "Ajuste 2" }, first["entries"]!.AsArray().Select(entry => entry!["note"]!.GetValue<string>()));
        Assert.Equal(new[] { "Ajuste 1" }, second["entries"]!.AsArray().Select(entry => entry!["note"]!.GetValue<string>()));
        Assert.Null(second["next_cursor"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(admin, $"/api/v1/customers/{customer}/credit?cursor=garbage")).StatusCode);
    }

    [Fact]
    public async Task CustomerList_WithBalance_KeepsOnlyCustomersThatOwe()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var debtor = await CustomerWithCreditAsync(admin, "100000.0000", "5000.0000", "Beto Deudor");
        await CustomerWithCreditAsync(admin, "100000.0000", name: "Carla Al Dia");

        var all = (await GetOkAsync(admin, "/api/v1/customers"))["data"]!.AsArray();
        var owing = (await GetOkAsync(admin, "/api/v1/customers?with_balance=true"))["data"]!.AsArray();

        Assert.Equal(2, all.Count);
        var only = Assert.Single(owing)!;
        Assert.Equal(debtor, only["id"]!.GetValue<Guid>());
        Assert.Equal(5000m, Dec(only["balance"]));
        Assert.Equal(100000m, Dec(only["credit_limit"]));
    }

    [Fact]
    public async Task PaymentReceipt_ShowsTheBalanceBeforeAndAfter()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "80000.0000");
        var paid = await OkAsync(await PayAsync(till.Client, customer, new { method_id = PaymentMethodIds.Cash, amount = "30000.0000", note = "Abono" }), HttpStatusCode.Created);
        var paymentId = paid["entry"]!["id"]!.GetValue<Guid>();

        var receipt = await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit/payments/{paymentId}/receipt");

        Assert.Equal(paymentId, receipt["payment_id"]!.GetValue<Guid>());
        Assert.Equal(30000m, Dec(receipt["amount"]));
        Assert.Equal(80000m, Dec(receipt["balance_before"]));
        Assert.Equal(50000m, Dec(receipt["balance_after"]));
        Assert.Equal("Efectivo", receipt["method"]!["name"]!.GetValue<string>());
        Assert.Equal("Ana Perez", receipt["customer"]!["name"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/customers/{customer}/credit/payments/{Guid.NewGuid()}/receipt")).StatusCode);
    }

    [Fact]
    public async Task CreditLedger_IsAppendOnlyForTheApplicationRole()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CustomerWithCreditAsync(admin, "500000.0000", "1000.0000");

        await using var connection = new NpgsqlConnection(Fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"UPDATE customers.customer_credit_entries SET amount = 1 WHERE customer_id = '{customer}'", connection);
        var exception = await Assert.ThrowsAnyAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Contains("permission denied", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
