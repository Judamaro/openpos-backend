// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>PAG-03: layaway ("separado") with partial payments, stock reservation, cancellation and the sales settings.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesLayawayTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private async Task<Guid> NewCustomerAsync(HttpClient admin, string name = "Ana Perez") =>
        IdOf(await CreatedAsync(admin, "/api/v1/customers", new { full_name = name, type = "PERSON" }));

    private async Task<Guid> CreditCustomerAsync(HttpClient admin)
    {
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Credito", type = "PERSON" });
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{IdOf(customer)}/credit", customer["version"]!.GetValue<int>(), new { enabled = true, limit = "500000.0000" }));
        return IdOf(customer);
    }

    private async Task<Guid> StoreCreditMethodAsync(HttpClient admin) =>
        IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "fiado", name = "Fiado", kind = "STORE_CREDIT", requires_reference = false, sort_order = 9 }));

    private async Task<JsonNode> SaleForAsync(HttpClient client, Product product, Guid customerId, string quantity = "1") =>
        await AddAsync(client, await NewSaleAsync(client, extra: new { customer_id = customerId }), product, quantity);

    private static Task<HttpResponseMessage> PostVersionedAsync(HttpClient client, string url, JsonNode sale, object body, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{VersionOf(sale)}\"");
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> TryStartAsync(HttpClient client, JsonNode sale, object[] payments, DateTimeOffset? expiresAt = null, string? key = null) =>
        PostVersionedAsync(client, $"/api/v1/sales/{IdOf(sale)}/layaway", sale, new { payments, expires_at = expiresAt }, key);

    private static Task<HttpResponseMessage> TryPayAsync(HttpClient client, JsonNode sale, object[] payments, string? key = null) =>
        PostVersionedAsync(client, $"/api/v1/sales/{IdOf(sale)}/payments", sale, new { payments }, key);

    private static Task<HttpResponseMessage> TryCancelAsync(HttpClient client, JsonNode sale, string? reason = "Cliente desiste", Guid? refundMethod = null, string? key = null) =>
        PostVersionedAsync(client, $"/api/v1/sales/{IdOf(sale)}/cancel-layaway", sale, new { reason, refund_method_id = refundMethod }, key);

    private Task<string?> StatusOfAsync(JsonNode sale) => ScalarAsync<string>("SELECT status FROM sales.sales WHERE id = @id", ("id", IdOf(sale)));

    private Task<decimal> ReservedAsync(Guid branchId, Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce((SELECT reserved FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v), 0)", ("b", branchId), ("v", variantId));

    private async Task<JsonNode> StartedAsync(HttpClient client, JsonNode sale, string deposit = "60000.0000") =>
        await OkAsync(await TryStartAsync(client, sale, [CashPayment(deposit)]));

    [Fact]
    public async Task Layaway_TwoPaymentsOnDifferentSessionsAndDays_CompletesWithTheTicketOnlyAtTheEnd()
    {
        var till = await OpenTillAsync();
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var customer = await NewCustomerAsync(admin);
        var sale = await SaleForAsync(till.Client, product, customer);

        var started = await StartedAsync(till.Client, sale);

        Assert.Equal("PARTIALLY_PAID", started["status"]!.GetValue<string>());
        Assert.Null(started["ticket_number"]);
        Assert.Equal(60000m, Dec(started["paid_total"]));
        Assert.Equal(240000m, Dec(started["layaway_balance"]));
        Assert.NotNull(started["layaway_expires_at"]);
        Assert.Equal(1m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(1m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(0, await CountAsync("inventory.stock_movements", "type = 'SALE'"));
        Assert.Equal(160000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(1, await OutboxCountAsync("sale.layaway_created"));
        Assert.Equal(0, await OutboxCountAsync("sale.completed"));

        await CloseSessionAsync(till.Client, till.SessionId, "160000.0000", "160000.0000");
        Clock.Advance(TimeSpan.FromDays(1));
        var second = await OpenAsync(till.Client, till.RegisterId, "160000.0000");

        var done = await OkAsync(await TryPayAsync(till.Client, started, [CashPayment("240000.0000")]));

        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.NotNull(done["ticket_number"]);
        Assert.Equal(300000m, Dec(done["paid_total"]));
        Assert.Equal(0m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(0m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", "type = 'SALE'"));
        Assert.Equal(0, await CountAsync("inventory.stock_reservations"));
        Assert.Equal(400000m, await ExpectedViaApiAsync(admin, IdOf(second)));
        Assert.Equal(2, await CountAsync("sales.payments"));
        Assert.Equal(2, await CountAsync("cash.cash_session_entries", "type = 'SALE_PAYMENT'"));
        await DispatchOutboxAsync();
        Assert.Equal(1, await OutboxCountAsync("sale.layaway_payment_recorded"));
        Assert.Equal(1, await OutboxCountAsync("sale.completed"));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.completed'");
        Assert.Contains("60000", payload);
        Assert.Contains("240000", payload);
    }

    [Fact]
    public async Task Layaway_ReceiptShowsTotalPaidBalanceAndExpiry()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));
        var started = await StartedAsync(till.Client, sale);

        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(started)}/receipt");

        Assert.Equal("PARTIALLY_PAID", receipt["status"]!.GetValue<string>());
        Assert.Equal(240000m, Dec(receipt["layaway"]!["balance"]));
        Assert.Equal(60000m, Dec(receipt["layaway"]!["paid"]));
        Assert.Equal(300000m, Dec(receipt["layaway"]!["total"]));
    }

    [Fact]
    public async Task Layaway_BelowTheMinimumDeposit_ReturnsDepositTooLow()
    {
        var till = await OpenTillAsync();
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));

        var response = await TryStartAsync(till.Client, sale, [CashPayment("59999.0000")]);

        Assert.Equal("DEPOSIT_TOO_LOW", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("DRAFT", await StatusOfAsync(sale));
        Assert.Equal(0m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(0, await CountAsync("sales.payments"));
    }

    [Fact]
    public async Task Layaway_WithTheWholeTotal_IsRejectedBecauseThatIsACompletion()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));

        var response = await TryStartAsync(till.Client, sale, [CashPayment("300000.0000")]);

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal("DRAFT", await StatusOfAsync(sale));
    }

    [Fact]
    public async Task Layaway_WithoutACustomer_ReturnsCustomerRequired()
    {
        var till = await OpenTillAsync();
        var (product, _, _) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleOfAsync(till.Client, product);

        var response = await TryStartAsync(till.Client, sale, [CashPayment("60000.0000")]);

        Assert.Equal("CUSTOMER_REQUIRED", (await FailureAsync(response)).Code);
    }

    [Fact]
    public async Task Layaway_WithAStoreCreditPayment_ReturnsMethodNotAllowed()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var method = await StoreCreditMethodAsync(admin);
        var sale = await SaleForAsync(till.Client, product, await CreditCustomerAsync(admin));

        var response = await TryStartAsync(till.Client, sale, [new { id = Guid.CreateVersion7(), method_id = method, amount = "60000.0000" }]);

        Assert.Equal("METHOD_NOT_ALLOWED", (await FailureAsync(response)).Code);
        Assert.Equal("DRAFT", await StatusOfAsync(sale));
    }

    [Fact]
    public async Task Layaway_ReservationBlocksSellingTheLastUnitsElsewhere()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));

        var other = await SaleOfAsync(till.Client, product);
        var response = await TryCompleteAsync(till.Client, other, [CashPayment("300000.0000")]);

        Assert.Equal("INSUFFICIENT_STOCK", (await FailureAsync(response)).Code);
        Assert.Equal("DRAFT", await StatusOfAsync(other));
    }

    [Fact]
    public async Task Layaway_WithoutStockToReserve_ReturnsInsufficientStockAndWritesNothing()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin), "2");

        var response = await TryStartAsync(till.Client, sale, [CashPayment("120000.0000")]);

        Assert.Equal("INSUFFICIENT_STOCK", (await FailureAsync(response)).Code);
        Assert.Equal("DRAFT", await StatusOfAsync(sale));
        Assert.Equal(0, await CountAsync("inventory.stock_reservations"));
        Assert.Equal(0, await CountAsync("cash.cash_session_entries", "type = 'SALE_PAYMENT'"));
    }

    [Fact]
    public async Task Payments_WithTheSaleNotPartiallyPaid_ReturnSaleNotPartiallyPaid()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));

        var response = await TryPayAsync(till.Client, sale, [CashPayment("1000.0000")]);

        Assert.Equal("SALE_NOT_PARTIALLY_PAID", (await FailureAsync(response)).Code);
    }

    [Fact]
    public async Task Payments_InTheSameSession_AccumulateWithoutCompleting()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));

        var next = await OkAsync(await TryPayAsync(till.Client, started, [CardPayment("100000.0000")]));

        Assert.Equal("PARTIALLY_PAID", next["status"]!.GetValue<string>());
        Assert.Equal(160000m, Dec(next["paid_total"]));
        Assert.Equal(140000m, Dec(next["layaway_balance"]));
        Assert.Null(next["ticket_number"]);
        Assert.Equal(160000m, await ExpectedViaApiAsync(admin, till.SessionId)); // the card payment does not touch the cash
    }

    [Fact]
    public async Task Layaway_WhenRetriedWithTheSameKey_HappensOnce()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));
        var payments = new[] { CashPayment("60000.0000") };
        var startKey = Guid.NewGuid().ToString();

        await OkAsync(await TryStartAsync(till.Client, sale, payments, key: startKey));
        await OkAsync(await TryStartAsync(till.Client, sale, payments, key: startKey));

        Assert.Equal(1, await CountAsync("sales.payments"));
        Assert.Equal(1, await CountAsync("cash.cash_session_entries", "type = 'SALE_PAYMENT'"));

        var started = await GetSaleAsync(till.Client, sale);
        var payKey = Guid.NewGuid().ToString();
        var installment = new[] { CashPayment("10000.0000") };
        await OkAsync(await TryPayAsync(till.Client, started, installment, payKey));
        await OkAsync(await TryPayAsync(till.Client, started, installment, payKey));

        Assert.Equal(2, await CountAsync("sales.payments"));
        Assert.Equal(170000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task Cancel_WithACashRefund_ReleasesTheReservationAndReturnsTheCashFromTheOpenSession()
    {
        var till = await OpenTillAsync("supervisor");
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));

        var cancelled = await OkAsync(await TryCancelAsync(till.Client, started));

        Assert.Equal("CANCELLED", cancelled["status"]!.GetValue<string>());
        Assert.Equal("Cliente desiste", cancelled["cancel_reason"]!.GetValue<string>());
        Assert.Equal(0m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(1m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(0, await CountAsync("inventory.stock_movements", "type = 'SALE'"));
        Assert.Equal(1, await CountAsync("cash.cash_session_entries", "type = 'SALE_REFUND'"));
        Assert.Equal(100000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(1, await AuditCountAsync("sale.layaway.cancelled"));
        Assert.Equal(1, await OutboxCountAsync("sale.layaway_cancelled"));
        var retry = await TryCancelAsync(till.Client, cancelled, key: Guid.NewGuid().ToString());
        Assert.Equal("SALE_NOT_PARTIALLY_PAID", (await FailureAsync(retry)).Code);
    }

    [Fact]
    public async Task Cancel_WithAStoreCreditRefund_CreditsTheCustomerAndTouchesNoCash()
    {
        var till = await OpenTillAsync("supervisor");
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CreditCustomerAsync(admin);
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, customer));

        var cancelled = await OkAsync(await TryCancelAsync(till.Client, started, refundMethod: method));

        Assert.Equal("CANCELLED", cancelled["status"]!.GetValue<string>());
        Assert.Equal(-60000m, Dec((await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit"))["balance"]));
        Assert.Equal(0, await CountAsync("cash.cash_session_entries", "type = 'SALE_REFUND'"));
        Assert.Equal(160000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task Cancel_FromARegisterOfAnotherBranch_ReturnsRegisterMismatchAndChangesNothing()
    {
        var till = await OpenTillAsync("supervisor");
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CreditCustomerAsync(admin);
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, customer));
        var branch = await OkAsync(await admin.PostAsJsonAsync("/api/v1/branches", new { code = "sur-2", name = "Sucursal Sur", timezone = "America/Bogota" }, Json), HttpStatusCode.Created);
        var register = await OkAsync(await admin.PostAsJsonAsync("/api/v1/registers", new { branch_id = IdOf(branch), code = "S1", name = "Caja S1" }, Json), HttpStatusCode.Created);
        var (_, deviceToken) = await PairTerminalAsync(admin, IdOf(register));
        var elsewhere = NewClient();
        elsewhere.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await elsewhere.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = till.User.Username, pin = till.User.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        elsewhere.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());

        var response = await TryCancelAsync(elsewhere, started, refundMethod: method);

        Assert.Equal("SALE_REGISTER_MISMATCH", (await FailureAsync(response)).Code);
        Assert.Equal("PARTIALLY_PAID", await StatusOfAsync(started));
        Assert.Equal(1m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(0m, Dec((await GetOkAsync(admin, $"/api/v1/customers/{customer}/credit"))["balance"]));
        Assert.Equal(0, await AuditCountAsync("sale.layaway.cancelled"));
    }

    [Fact]
    public async Task Layaway_WithAnExpiryBeyondTheMaximum_IsRejectedBeforeReservingStock()
    {
        var till = await OpenTillAsync();
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));

        var response = await TryStartAsync(till.Client, sale, [CashPayment("60000.0000")], DateTimeOffset.UtcNow.AddDays(400));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DRAFT", await StatusOfAsync(sale));
        Assert.Equal(0m, await ReservedAsync(branchId, product.VariantId));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Equal(HttpStatusCode.OK, (await TryStartAsync(till.Client, sale, [CashPayment("60000.0000")], DateTimeOffset.UtcNow.AddDays(300))).StatusCode);
    }

    [Fact]
    public async Task Cancel_WithoutThePermission_IsForbidden()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));

        var response = await TryCancelAsync(till.Client, started);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("PARTIALLY_PAID", await StatusOfAsync(started));
    }

    [Fact]
    public async Task Cancel_WithoutAReason_IsRejected()
    {
        var till = await OpenTillAsync("supervisor");
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));

        var response = await TryCancelAsync(till.Client, started, reason: " ");

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal("PARTIALLY_PAID", await StatusOfAsync(started));
    }

    [Fact]
    public async Task List_OfPartiallyPaid_FlagsTheExpiredLayaways()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));
        await OkAsync(await TryStartAsync(till.Client, sale, [CashPayment("60000.0000")], Clock.UtcNow.AddDays(10)));

        var before = Assert.Single((await GetOkAsync(till.Client, "/api/v1/sales?status=PARTIALLY_PAID"))["data"]!.AsArray())!;
        Assert.False(before["expired"]!.GetValue<bool>());
        Assert.Equal(240000m, Dec(before["balance"]));
        Assert.Equal(60000m, Dec(before["paid_total"]));

        Clock.Advance(TimeSpan.FromDays(11));

        var after = Assert.Single((await GetOkAsync(till.Client, "/api/v1/sales?status=PARTIALLY_PAID"))["data"]!.AsArray())!;
        Assert.True(after["expired"]!.GetValue<bool>());
        Assert.Equal("PARTIALLY_PAID", await StatusOfAsync(sale)); // nothing is cancelled automatically
    }

    [Fact]
    public async Task Void_OfALayawayCompletedSale_WorksLikeAnyCompletedSale()
    {
        var till = await OpenTillAsync("supervisor");
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        var started = await StartedAsync(till.Client, await SaleForAsync(till.Client, product, await NewCustomerAsync(admin)));
        var done = await OkAsync(await TryPayAsync(till.Client, started, [CashPayment("240000.0000")]));

        var voided = await OkAsync(await TryVoidAsync(till.Client, done));

        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(1m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(100000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task Settings_DefaultToTwentyPercentAndThirtyDays_AndAreUpdatedWithAudit()
    {
        var admin = await CreateAdminClientAsync();

        var defaults = await GetOkAsync(admin, "/api/v1/settings/sales");
        Assert.Equal(20m, Dec(defaults["layaway_min_deposit_percent"]));
        Assert.Equal(30, defaults["layaway_days"]!.GetValue<int>());

        var updated = await OkAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/sales", new { layaway_min_deposit_percent = "35.5", layaway_days = 10 }));
        Assert.Equal(35.5m, Dec(updated["layaway_min_deposit_percent"]));
        Assert.Equal(10, updated["layaway_days"]!.GetValue<int>());
        Assert.Equal(1, await AuditCountAsync("sales.settings.updated"));

        var invalid = await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/sales", new { layaway_days = 0 });
        Assert.False(invalid.IsSuccessStatusCode);
        Assert.Equal(10, (await GetOkAsync(admin, "/api/v1/settings/sales"))["layaway_days"]!.GetValue<int>());
    }

    [Fact]
    public async Task Settings_ChangeTheMinimumDepositAndTheDefaultExpiry()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        await OkAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/sales", new { layaway_min_deposit_percent = "50", layaway_days = 10 }));
        var sale = await SaleForAsync(till.Client, product, await NewCustomerAsync(admin));

        Assert.Equal("DEPOSIT_TOO_LOW", (await FailureAsync(await TryStartAsync(till.Client, sale, [CashPayment("100000.0000")]))).Code);

        var started = await OkAsync(await TryStartAsync(till.Client, sale, [CashPayment("150000.0000")]));
        var expires = started["layaway_expires_at"]!.GetValue<DateTimeOffset>();
        Assert.InRange((expires - Clock.UtcNow).TotalDays, 9.9, 10.1);
    }

    [Fact]
    public async Task Settings_AsCashier_CanBeReadButNotUpdated()
    {
        var till = await OpenTillAsync();

        var settings = await GetOkAsync(till.Client, "/api/v1/settings/sales");

        Assert.Equal(20m, Dec(settings["layaway_min_deposit_percent"]));
        Assert.Equal(30, settings["layaway_days"]!.GetValue<int>());
        Assert.NotNull(settings["version"]);
        var patch = await SendAsync(till.Client, HttpMethod.Patch, "/api/v1/settings/sales", new { layaway_days = 10 });
        Assert.Equal(HttpStatusCode.Forbidden, patch.StatusCode);
    }

    [Fact]
    public async Task Settings_WithOnlyPaymentsManage_CanStillBeRead()
    {
        await CompleteSetupAsync();
        var client = CreateAuthenticatedClient(PermissionCodes.SettingsPaymentsManage);

        var settings = await GetOkAsync(client, "/api/v1/settings/sales");

        Assert.Equal(20m, Dec(settings["layaway_min_deposit_percent"]));
    }

    [Fact]
    public async Task Settings_WithoutEitherPermission_AreForbidden()
    {
        await CompleteSetupAsync();
        var client = CreateAuthenticatedClient(PermissionCodes.SettingsBusinessRead);

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(client, "/api/v1/settings/sales")).StatusCode);
    }

    [Fact]
    public async Task TheSeededReceiptTemplates_HaveTheLayawayBlockOnceAndTheMigrationStatementIsIdempotent()
    {
        await CompleteSetupAsync();

        Assert.Equal(2, await CountAsync("sales.print_templates", "body LIKE '%has_layaway%' AND body LIKE '%SEPARADO%'"));
        var before = await ScalarAsync<long>("SELECT sum(version) FROM sales.print_templates");

        await ExecuteSqlAsync(OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations.LayawayPartialPayments.SeededLayawayBlockSql("0193a000-0000-7000-8000-000000000a80"));

        Assert.Equal(before, await ScalarAsync<long>("SELECT sum(version) FROM sales.print_templates"));
    }
}
