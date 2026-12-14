// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>PAG-01 (payment methods) and the per-register cash settings (CAJ-01/02/04).</summary>
public sealed class CashPaymentMethodTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    [Fact]
    public async Task The_default_methods_are_cash_card_and_transfer()
    {
        var cashier = await CreateCashierClientAsync();

        var list = (await GetOkAsync(cashier.Client, "/api/v1/payment-methods?active=true"))["data"]!.AsArray();

        Assert.Equal(new[] { "cash", "card", "transfer" }, list.Select(node => node!["code"]!.GetValue<string>()));
        var cash = list[0]!;
        Assert.Equal("Efectivo", cash["name"]!.GetValue<string>());
        Assert.Equal("CASH", cash["kind"]!.GetValue<string>());
        Assert.True(cash["opens_drawer"]!.GetValue<bool>());
        Assert.False(cash["requires_reference"]!.GetValue<bool>());
        Assert.Equal(PaymentMethodIds.Cash, cash["id"]!.GetValue<Guid>());
        var card = list[1]!;
        Assert.Equal("Tarjeta datáfono", card["name"]!.GetValue<string>());
        Assert.Equal("CARD", card["kind"]!.GetValue<string>());
        Assert.True(card["requires_reference"]!.GetValue<bool>());
        Assert.Null(card["plugin_provider"]);
        Assert.Null(card["branch_ids"]);
        Assert.Equal("TRANSFER", list[2]!["kind"]!.GetValue<string>());
        Assert.True(list[2]!["requires_reference"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Listing_needs_authentication_but_not_a_special_permission()
    {
        await CompleteSetupAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(Client, "/api/v1/payment-methods?active=true")).StatusCode);
        var nobody = CreateAuthenticatedClient("sales.create");
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(nobody, "/api/v1/payment-methods?active=true")).StatusCode);
    }

    [Fact]
    public async Task An_administrator_creates_updates_and_deactivates_a_method()
    {
        var admin = await CreateAdminClientAsync();

        var created = await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "Wallet", name = "Billetera digital", kind = "OTHER", requires_reference = true, sort_order = 10, plugin_provider = "acme-pay" });

        Assert.Equal("wallet", created["code"]!.GetValue<string>());
        Assert.Equal("ACTIVE", created["status"]!.GetValue<string>());
        Assert.Equal("acme-pay", created["plugin_provider"]!.GetValue<string>());
        var id = IdOf(created);

        var patched = await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { name = "Billetera", sort_order = 5 }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var body = await ReadAsync(patched);
        Assert.Equal("Billetera", body["name"]!.GetValue<string>());
        Assert.Equal(2, body["version"]!.GetValue<int>());

        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { status = "INACTIVE" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { status = "INACTIVE" }, "\"2\"")).StatusCode);

        var cashier = await CreateCashierClientAsync();
        var active = (await GetOkAsync(cashier.Client, "/api/v1/payment-methods?active=true"))["data"]!.AsArray();
        Assert.DoesNotContain("wallet", active.Select(node => node!["code"]!.GetValue<string>()));
        Assert.Equal(4, (await GetOkAsync(admin, "/api/v1/payment-methods"))["data"]!.AsArray().Count);
        Assert.Single((await GetOkAsync(admin, "/api/v1/payment-methods?active=false"))["data"]!.AsArray());
        Assert.Equal(1, (await AuditCountAsync("cash.payment_method.created")));
        Assert.Equal(2, (await AuditCountAsync("cash.payment_method.updated")));
    }

    [Fact]
    public async Task Patching_needs_if_match_and_the_code_must_be_unique_and_well_formed()
    {
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));

        Assert.Equal((HttpStatusCode)428, (await SendAsync(admin, HttpMethod.Patch, $"/api/v1/payment-methods/{id}", new { name = "x" })).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "CODE_TAKEN"), (await FailureAsync(await PostAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Otro", kind = "OTHER" }))));
        Assert.Equal("CODE_TAKEN", (await FailureAsync(await PostAsync(admin, "/api/v1/payment-methods", new { code = "CASH", name = "Otro", kind = "OTHER" }))).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(admin, "/api/v1/payment-methods", new { code = "no good", name = "Otro", kind = "OTHER" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(admin, "/api/v1/payment-methods", new { code = "ok-code", name = "", kind = "OTHER" })).StatusCode);
    }

    [Fact]
    public async Task A_method_can_be_limited_to_some_branches()
    {
        var admin = await CreateAdminClientAsync();
        var setup = await CompleteSetupAsync();
        var other = Guid.CreateVersion7();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "local", name = "Local", kind = "OTHER", branch_ids = new[] { other } }));

        Assert.DoesNotContain("local", (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={setup.BranchId}"))["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
        Assert.Contains("local", (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={other}"))["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));

        var cleared = await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { branch_ids = (Guid[]?)null }, "\"1\"");
        Assert.Null((await ReadAsync(cleared))["branch_ids"]);
        Assert.Contains("local", (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={setup.BranchId}"))["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Only_a_payments_administrator_manages_methods()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(cashier.Client, "/api/v1/payment-methods", new { code = "x1", name = "X", kind = "OTHER" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(cashier.Client, $"/api/v1/payment-methods/{id}", new { name = "x" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.DeleteAsync($"/api/v1/payment-methods/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, $"/api/v1/payment-methods/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_method_without_payments_can_be_deleted_but_a_used_one_can_only_be_deactivated()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var unused = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellByCardAsync(session, 5000m);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/payment-methods/{unused}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/payment-methods/{unused}")).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), (await FailureAsync(await admin.DeleteAsync($"/api/v1/payment-methods/{PaymentMethodIds.Card}"))));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/payment-methods/{Guid.CreateVersion7()}")).StatusCode);
    }

    [Fact]
    public async Task The_kind_of_a_method_with_payments_is_fixed_but_an_unused_one_can_change_it()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var unused = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellByCardAsync(session, 5000m);

        // A late sync rewrites the closing totals by method: a method that changed kind would be both the cash row and a non-cash row.
        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Card}", new { kind = "CASH" }, "\"1\"")));
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Card}", new { name = "Tarjeta" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/payment-methods/{unused}", new { kind = "OTHER" }, "\"1\"")).StatusCode);
    }

    [Fact]
    public async Task A_method_only_declared_at_closing_keeps_its_kind_while_the_declaration_remains()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var gift = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(cashier.Client, session)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(cashier.Client, session, "50000.0000", methodCounts: new[] { new { method_id = gift, amount = "0.0000" } })).StatusCode);

        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{gift}", new { kind = "CASH" }, "\"1\"")));
    }

    [Fact]
    public async Task A_declared_count_of_a_method_that_became_cash_after_the_check_is_refused()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var gift = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(cashier.Client, session)).StatusCode);

        // The declaration checked that the method was not cash; the kind changes before its save takes the lock of the method.
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<CashDbContext>();
            var tracked = await db.CashSessions.SingleAsync(candidate => candidate.Id == session);
            var declared = tracked.Declare(Guid.CreateVersion7(), DateTimeOffset.UtcNow, 50000m, null, [new OpenPos.Modules.Cash.Domain.MethodCount(gift, 0m)], 50000m, 100000m);
            Assert.True(declared.IsSuccess);
            await ExecuteSqlAsync("UPDATE cash.payment_methods SET kind = 'CASH' WHERE id = @id", ("id", gift));
            await db.SaveChangesAsync();
        }));
        Assert.Null(await ScalarAsync<DateTimeOffset?>("SELECT declared_at FROM cash.cash_sessions WHERE id = @id", ("id", session)));
    }

    [Fact]
    public async Task A_ledger_line_that_carries_a_kind_the_method_no_longer_has_is_refused()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var gift = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));

        // The kind changed after the sale resolved it: the line it would write is stale and the write fails instead of creating mixed history.
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/payment-methods/{gift}", new { kind = "OTHER" }, "\"1\"")).StatusCode);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(session, Guid.CreateVersion7(), [new SalePaymentEntry(gift, PaymentMethodKind.Voucher, 1000m, null, 0m)])));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM cash.cash_session_entries WHERE payment_method_id = @id", ("id", gift)));
    }

    [Fact]
    public async Task A_refund_of_a_payment_taken_before_its_method_changed_kind_is_still_recorded()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var drawer = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "drawer2", name = "Caja 2", kind = "CASH" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        var saleId = Guid.CreateVersion7();
        Assert.True((await WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(session, saleId, [new SalePaymentEntry(drawer, PaymentMethodKind.Cash, 1000m, 1000m, 0m)]))).IsSuccess);

        // A kind changed before kinds were fixed (the upgrade): the void gives the payment back with the kind it was taken with.
        await ExecuteSqlAsync("UPDATE cash.payment_methods SET kind = 'OTHER' WHERE id = @id", ("id", drawer));

        Assert.True((await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(session, saleId, [new SaleRefundEntry(drawer, PaymentMethodKind.Cash, 1000m)]))).IsSuccess);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(session, Guid.CreateVersion7(), [new SalePaymentEntry(drawer, PaymentMethodKind.Cash, 500m, 500m, 0m)])));
    }

    [Fact]
    public async Task The_last_active_cash_method_cannot_be_deactivated_changed_or_deleted()
    {
        var admin = await CreateAdminClientAsync();

        Assert.Equal("INVALID_STATE", (await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { status = "INACTIVE" }, "\"1\""))).Code);
        Assert.Equal("INVALID_STATE", (await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { kind = "OTHER" }, "\"1\""))).Code);
        Assert.Equal("INVALID_STATE", (await FailureAsync(await admin.DeleteAsync($"/api/v1/payment-methods/{PaymentMethodIds.Cash}"))).Code);

        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "cash-eur", name = "Efectivo EUR", kind = "CASH" });
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { status = "INACTIVE" }, "\"1\"")).StatusCode);
    }

    [Fact]
    public async Task Sales_resolve_methods_by_id_or_by_code_through_the_catalog_contract()
    {
        var admin = await CreateAdminClientAsync();
        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "retired", name = "Retirado", kind = "OTHER", status = "INACTIVE" });
        var retired = (await GetOkAsync(admin, "/api/v1/payment-methods"))["data"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "retired")!;
        await PatchAsync(admin, $"/api/v1/payment-methods/{IdOf(retired)}", new { status = "INACTIVE" }, "\"1\"");
        var setup = await CompleteSetupAsync();

        var catalog = await WithScopeAsync(async sp =>
        {
            var methods = sp.GetRequiredService<IPaymentMethodCatalog>();
            return (
                await methods.GetByIdsAsync([PaymentMethodIds.Cash, Guid.CreateVersion7()]),
                await methods.GetByCodesAsync(["CARD", "transfer", "nope"]),
                await methods.ListActiveAsync(setup.BranchId),
                await methods.GetByCodesAsync(["retired"]));
        });

        Assert.Equal(PaymentMethodKind.Cash, catalog.Item1.Single().Kind);
        Assert.True(catalog.Item1.Single().OpensDrawer);
        Assert.Equivalent(new[] { "card", "transfer" }, catalog.Item2.Select(paymentMethod => paymentMethod.Code));
        Assert.True(catalog.Item2.Single(paymentMethod => paymentMethod.Code == "card").RequiresReference);
        Assert.Equal(new[] { "cash", "card", "transfer" }, catalog.Item3.Select(paymentMethod => paymentMethod.Code));
        Assert.False(catalog.Item4.Single().IsActive);
        Assert.False(catalog.Item4.Single().IsAvailableIn(setup.BranchId));
    }

    // ----- register settings --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Register_cash_settings_default_and_can_be_replaced()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var url = $"/api/v1/registers/{setup.RegisterId}/cash-settings";

        var defaults = await GetOkAsync(admin, url);
        Assert.False(defaults["allow_shared_session"]!.GetValue<bool>());
        Assert.True(defaults["blind_close"]!.GetValue<bool>());
        Assert.Equal(0m, Dec(defaults["opening_difference_threshold"]));
        Assert.Equal(2000m, Dec(defaults["closing_tolerance"]));
        Assert.Equal(500000m, Dec(defaults["withdrawal_approval_threshold"]));

        var saved = await OkAsync(await PutLatestAsync(admin, url, new { allow_shared_session = true, blind_close = false, opening_difference_threshold = "1000.0000", closing_tolerance = "5000.0000", withdrawal_approval_threshold = 250000 }));
        Assert.True(saved["allow_shared_session"]!.GetValue<bool>());
        Assert.False(saved["blind_close"]!.GetValue<bool>());
        Assert.Equal(5000m, Dec(saved["closing_tolerance"]));
        Assert.Equal(250000m, Dec(saved["withdrawal_approval_threshold"]));

        var disabled = await OkAsync(await PutLatestAsync(admin, url, new { withdrawal_approval_threshold = (decimal?)null }));
        Assert.Null(disabled["withdrawal_approval_threshold"]);
        Assert.False(disabled["allow_shared_session"]!.GetValue<bool>(), "a PUT replaces every field: absent ones take their default");
        Assert.Equal(2, (await AuditCountAsync("cash.register_settings.updated")));
    }

    [Fact]
    public async Task Register_cash_settings_are_validated_and_need_the_branch_management_permission()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var url = $"/api/v1/registers/{setup.RegisterId}/cash-settings";

        Assert.Equal(HttpStatusCode.BadRequest, (await PutLatestAsync(admin, url, new { closing_tolerance = "-1.0000" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"/api/v1/registers/{Guid.CreateVersion7()}/cash-settings", new { }, "\"0\"")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/registers/{Guid.CreateVersion7()}/cash-settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(cashier.Client, url, new { blind_close = false }, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, url)).StatusCode);
    }
}
