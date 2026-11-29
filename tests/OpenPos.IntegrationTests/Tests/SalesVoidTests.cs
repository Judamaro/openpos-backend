// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-06 (void with authorization) and the CFG-02 override scenario for voids.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesVoidTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private async Task<(Till Till, JsonNode Sale, Product Product, Guid BranchId, (HttpClient Client, TestUser User) Supervisor)> CompletedCashSaleAsync(string quantity = "2")
    {
        var till = await OpenTillAsync();
        var (product, branchId, _) = await TrackedProductAsync("Gaseosa", "3500.0000", "10");
        var supervisor = await CreateSupervisorClientAsync();
        var sale = await SaleOfAsync(till.Client, product, quantity);
        var done = await CompleteAsync(till.Client, sale, CashPayment((3500m * decimal.Parse(quantity)).ToString("F4", System.Globalization.CultureInfo.InvariantCulture)));
        return (till, done, product, branchId, supervisor);
    }

    [Fact]
    public async Task Void_WithSupervisorOverride_VoidsRestoresStockAndLowersExpectedCash()
    {
        var (till, sale, product, branchId, supervisor) = await CompletedCashSaleAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(8m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(107000m, await ExpectedViaApiAsync(admin, till.SessionId));
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");

        var voided = await OkAsync(await TryVoidAsync(till.Client, sale, "TYPING_ERROR", "digitó mal", token));

        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(sale["ticket_number"]!.GetValue<string>(), voided["ticket_number"]!.GetValue<string>());
        Assert.Equal("REFUNDED", voided["payments"]![0]!["status"]!.GetValue<string>());
        Assert.Equal(supervisor.User.Id, voided["authorized_by"]!.GetValue<Guid>());
        Assert.Equal(10m, await StockAsync(branchId, product.VariantId));
        Assert.Equal(100000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", "type = 'SALE_VOID'"));
        Assert.Equal(1, await CountAsync("cash.cash_session_entries", "type = 'SALE_REFUND'"));
        var audit = await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'sale.voided'");
        Assert.Contains("TYPING_ERROR", audit);
        Assert.Equal(till.User.Id, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'sale.voided'"));
        Assert.Equal(supervisor.User.Id, await ScalarAsync<Guid>("SELECT authorized_by FROM platform.audit_log WHERE action = 'sale.voided'"));
        Assert.Equal(1, await OutboxCountAsync("sale.voided"));
        Assert.Equal(1, await OutboxCountAsync("payment.refunded"));
    }

    [Fact]
    public async Task Void_WhenTheOverrideTokenIsReused_ReturnsOverrideInvalid()
    {
        var (till, first, product, _, supervisor) = await CompletedCashSaleAsync("1");
        var second = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("3500.0000"));
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");

        await OkAsync(await TryVoidAsync(till.Client, first, overrideToken: token));
        var reuse = await TryVoidAsync(till.Client, second, overrideToken: token);

        Assert.Equal("OVERRIDE_INVALID", await ProblemCodeAsync(reuse, HttpStatusCode.Unauthorized));
        Assert.Equal("COMPLETED", await SaleStatusAsync(second));
    }

    [Fact]
    public async Task Void_ByCashierWithoutPermissionOrToken_IsForbidden()
    {
        var (till, sale, _, _, _) = await CompletedCashSaleAsync();

        var response = await TryVoidAsync(till.Client, sale);

        Assert.Equal("FORBIDDEN", await ProblemCodeAsync(response, HttpStatusCode.Forbidden));
        Assert.Equal("COMPLETED", await SaleStatusAsync(sale));

        // The denial is evaluated inside the handler and its transaction rolled back, yet the attempt is in the audit trail.
        var denied = await DeniedAuditAsync("FORBIDDEN");
        Assert.Equal("sales.void", denied!["permission"]!.GetValue<string>());
        Assert.True(denied["is_sensitive"]!.GetValue<bool>());
        Assert.Equal("POST /api/v1/sales/{id}/void", denied["route"]!.GetValue<string>());
        Assert.Equal(till.User.Id, await ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'security.permission_denied'"));
    }

    [Fact]
    public async Task Void_BySupervisorDirectly_VoidsWithoutLimit()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Televisor", "9000000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("9000000.0000"));

        var voided = await OkAsync(await TryVoidAsync(till.Client, sale));

        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(till.User.Id, voided["authorized_by"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Void_WithoutReasonOrUnknownReason_IsRejected()
    {
        var (till, sale, _, _, supervisor) = await CompletedCashSaleAsync();
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");

        Assert.Equal("VOID_REASON_REQUIRED", await ProblemCodeAsync(await TryVoidAsync(till.Client, sale, null, overrideToken: token), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(await TryVoidAsync(till.Client, sale, "NOPE", overrideToken: token), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Void_OfADraftOrAnAlreadyVoidedSale_IsNotVoidable()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "1000.0000");
        var draft = await SaleOfAsync(till.Client, product);
        var done = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        await OkAsync(await TryVoidAsync(till.Client, done));

        Assert.Equal("SALE_NOT_VOIDABLE", await ProblemCodeAsync(await TryVoidAsync(till.Client, draft), HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_VOIDABLE", await ProblemCodeAsync(await TryVoidAsync(till.Client, done), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Void_AboveTheLimitOfTheActor_ReturnsVoidAmountAboveLimit()
    {
        var setup = await CompleteSetupAsync();
        await ExecuteSqlAsync("INSERT INTO identity.role_permissions (role_id, permission_code) SELECT id, 'sales.void' FROM identity.roles WHERE code = 'cajero'");
        await ExecuteSqlAsync("""UPDATE identity.roles SET limits = '{"max_discount_percent":5,"max_void_amount":"1000.0000"}'::jsonb WHERE code = 'cajero'""");
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "1500.0000");
        var supervisor = await CreateSupervisorClientAsync();
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1500.0000"));

        var rejected = await TryVoidAsync(till.Client, sale);
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");
        var authorized = await OkAsync(await TryVoidAsync(till.Client, sale, overrideToken: token));

        var response = await ProblemCodeAsync(rejected, HttpStatusCode.Forbidden);
        Assert.Equal("VOID_AMOUNT_ABOVE_LIMIT", response);
        Assert.Equal("sales.void", (await DeniedAuditAsync("VOID_AMOUNT_ABOVE_LIMIT"))!["permission"]!.GetValue<string>());
        Assert.Equal("VOIDED", authorized["status"]!.GetValue<string>());
        Assert.Equal(supervisor.User.Id, authorized["authorized_by"]!.GetValue<Guid>());
        Assert.NotEqual(Guid.Empty, setup.BranchId);
    }

    [Fact]
    public async Task Void_OfASaleOfAClosedSession_NeedsThePermissionAndRefundsInTheCurrentSession()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "6000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("6000.0000"));
        await CloseSessionAsync(till.Client, till.SessionId, "106000.0000", "106000.0000");
        var newSession = await OpenAsync(till.Client, till.RegisterId, "106000.0000");
        var cashier = await CreateUserAsync("cajero");
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET allow_shared = true WHERE id = @id", ("id", IdOf(newSession)));

        var voided = await OkAsync(await TryVoidAsync(till.Client, sale));

        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(IdOf(newSession), await ScalarAsync<Guid>("SELECT session_id FROM cash.cash_session_entries WHERE type = 'SALE_REFUND'"));
        Assert.Equal(100000m, await ExpectedViaApiAsync(await CreateAdminClientAsync(), IdOf(newSession)));
        Assert.NotNull(cashier);
    }

    [Fact]
    public async Task Void_OfASaleOfAClosedSession_WithoutThePermission_ReturnsSessionClosed()
    {
        var setup = await CompleteSetupAsync();
        await ExecuteSqlAsync("INSERT INTO identity.role_permissions (role_id, permission_code) SELECT id, 'sales.void' FROM identity.roles WHERE code = 'cajero'");
        await ExecuteSqlAsync("""UPDATE identity.roles SET limits = '{"max_discount_percent":5,"max_void_amount":null}'::jsonb WHERE code = 'cajero'""");
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "6000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("6000.0000"));
        var admin = await CreateAdminClientAsync();
        await CloseSessionAsync(till.Client, till.SessionId, "106000.0000", "106000.0000");
        await OpenAsync(admin, setup.RegisterId, "106000.0000");

        var response = await TryVoidAsync(till.Client, sale);

        Assert.Equal("SESSION_CLOSED", await ProblemCodeAsync(response, HttpStatusCode.Forbidden));
        var denied = await DeniedAuditAsync("SESSION_CLOSED");
        Assert.Equal("sales.void.closed_session", denied!["permission"]!.GetValue<string>());
        Assert.True(denied["is_sensitive"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Void_OfACardSale_MarksTheRefundAsManualAndTouchesNoCash()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "6000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CardPayment("6000.0000"));

        await OkAsync(await TryVoidAsync(till.Client, sale));
        await DispatchOutboxAsync();

        Assert.Equal(0, await CountAsync("cash.cash_session_entries", "type = 'SALE_REFUND'"));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'payment.refunded'");
        Assert.Contains("\"requires_manual_refund\": true", payload);
    }

    [Fact]
    public async Task Void_WhenRetriedWithTheSameKey_ReturnsTheSameResultOnce()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "6000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("6000.0000"));
        var key = Guid.NewGuid().ToString();

        await OkAsync(await TryVoidAsync(till.Client, sale, idempotencyKey: key));
        var retry = await OkAsync(await TryVoidAsync(till.Client, sale, idempotencyKey: key));

        Assert.Equal("VOIDED", retry["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("sale.voided"));
    }
}
