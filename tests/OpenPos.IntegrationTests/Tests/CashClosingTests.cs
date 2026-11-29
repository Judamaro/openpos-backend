// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAJ-02: closing the cash session with a count, tolerance and approval, the automatic vault drop and the Z report.</summary>
public sealed class CashClosingTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    /// <summary>The scenario of the spec: float 100000, cash sales 350000 and a withdrawal of 200000, so 250000 are expected.</summary>
    private async Task<(CashierSession Cashier, Guid SessionId)> ScenarioAsync()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 350000m);
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP")).StatusCode);
        return (cashier, id);
    }

    // ----- tolerance and approval -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_shortage_within_the_tolerance_closes_without_approval_and_produces_the_z_report()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "249000.0000", floatLeft: "50000.0000"));
        Assert.Equal(250000m, Dec(declared["expected_cash"]));
        Assert.Equal(-1000m, Dec(declared["cash_difference"]));
        Assert.False(declared["out_of_tolerance"]!.GetValue<bool>());
        Assert.Equal(199000m, Dec(declared["vault_drop"]));

        var closed = await OkAsync(await CloseAsync(cashier.Client, id));

        Assert.Equal("CLOSED", closed["status"]!.GetValue<string>());
        Assert.Equal(250000m, Dec(closed["expected_cash"]));
        Assert.Equal(249000m, Dec(closed["counted_cash"]));
        Assert.Equal(-1000m, Dec(closed["cash_difference"]));
        Assert.Null(closed["approved_by"]);
        Assert.Equal(cashier.User.Id, closed["closed_by"]!.GetValue<Guid>());

        var report = await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report");
        Assert.Equal(250000m, Dec(report["cash"]!["expected_cash"]));
        Assert.Equal(-1000m, Dec(report["cash"]!["cash_difference"]));
        Assert.False(report["cash"]!["out_of_tolerance"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_shortage_beyond_the_tolerance_needs_a_note_and_the_authorization_of_a_supervisor()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "235000.0000"));
        Assert.Equal(-15000m, Dec(declared["cash_difference"]));
        Assert.True(declared["out_of_tolerance"]!.GetValue<bool>());

        Assert.Equal((HttpStatusCode.Forbidden, "DIFFERENCE_APPROVAL_REQUIRED"), (await FailureAsync(await CloseAsync(cashier.Client, id))));
        Assert.Equal((HttpStatusCode.Forbidden, "DIFFERENCE_APPROVAL_REQUIRED"), (await FailureAsync(await CloseAsync(cashier.Client, id, note: "Billete roto"))));
        Assert.Equal("CLOSING", (await GetSessionAsync(await CreateAdminClientAsync(), id))["status"]!.GetValue<string>());
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'code' = 'DIFFERENCE_APPROVAL_REQUIRED' AND after->>'permission' = 'cash.difference.approve'"));

        var supervisor = await CreateUserAsync("supervisor");
        var withoutNote = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.difference.approve");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"), (await FailureAsync(await CloseAsync(cashier.Client, id, overrideToken: withoutNote))));

        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.difference.approve");
        var closed = await OkAsync(await CloseAsync(cashier.Client, id, note: "Billete roto", overrideToken: token));

        Assert.Equal("CLOSED", closed["status"]!.GetValue<string>());
        Assert.Equal(supervisor.Id, closed["approved_by"]!.GetValue<Guid>());
        Assert.Equal("Billete roto", closed["closing_note"]!.GetValue<string>());
        Assert.Equal(-15000m, Dec(closed["cash_difference"]));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'cash.session.closed' AND authorized_by = @s", ("s", supervisor.Id))));
        Assert.Equal("SESSION_NOT_CLOSING", (await FailureAsync(await CloseAsync(cashier.Client, id, note: "x", overrideToken: token))).Code);
    }

    [Fact]
    public async Task An_override_for_another_permission_does_not_approve_the_difference()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "235000.0000");
        var supervisor = await CreateUserAsync("supervisor");
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.movement.approve");

        Assert.Equal("OVERRIDE_INVALID", (await FailureAsync(await CloseAsync(cashier.Client, id, note: "x", overrideToken: token))).Code);
    }

    [Fact]
    public async Task A_supervisor_can_close_a_session_beyond_the_tolerance_on_their_own_authority()
    {
        var (cashier, id) = await ScenarioAsync();
        var (supervisor, user) = await CreateSupervisorClientAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "265000.0000");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"), (await FailureAsync(await CloseAsync(supervisor, id))));
        var closed = await OkAsync(await CloseAsync(supervisor, id, note: "Sobrante sin explicación"));

        Assert.Equal(15000m, Dec(closed["cash_difference"]));
        Assert.Equal(user.Id, closed["approved_by"]!.GetValue<Guid>());
        Assert.Equal(user.Id, closed["closed_by"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task The_tolerance_is_the_one_the_session_opened_with()
    {
        var (cashier, id) = await ScenarioAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { closing_tolerance = "0.0000" })).StatusCode);
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "249000.0000");

        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(cashier.Client, id)).StatusCode);
    }

    [Fact]
    public async Task A_stricter_tolerance_turns_a_small_difference_into_an_approval()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { closing_tolerance = "500.0000" })).StatusCode);
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "99000.0000");

        Assert.Equal("DIFFERENCE_APPROVAL_REQUIRED", (await FailureAsync(await CloseAsync(cashier.Client, id))).Code);
    }

    [Fact]
    public async Task A_surplus_is_a_difference_too()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "260000.0000"));

        Assert.Equal(10000m, Dec(declared["cash_difference"]));
        Assert.True(declared["out_of_tolerance"]!.GetValue<bool>());
        Assert.Equal("DIFFERENCE_APPROVAL_REQUIRED", (await FailureAsync(await CloseAsync(cashier.Client, id))).Code);
    }

    // ----- the state machine --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_closing_steps_must_follow_the_order()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));

        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"), (await FailureAsync(await DeclareAsync(cashier.Client, id, "100000.0000"))));
        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"), (await FailureAsync(await CloseAsync(cashier.Client, id))));
        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"), (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"))));

        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(cashier.Client, id)).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"), (await FailureAsync(await StartClosingAsync(cashier.Client, id))));
        Assert.Equal((HttpStatusCode.Conflict, "NOT_DECLARED"), (await FailureAsync(await CloseAsync(cashier.Client, id))));
    }

    [Fact]
    public async Task The_count_can_be_declared_again_while_closing_and_the_last_one_counts()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var first = await OkAsync(await DeclareAsync(cashier.Client, id, "200000.0000"));
        var second = await OkAsync(await DeclareAsync(cashier.Client, id, "250000.0000", floatLeft: "100000.0000"));

        Assert.Equal(-50000m, Dec(first["cash_difference"]));
        Assert.Equal(0m, Dec(second["cash_difference"]));
        var closed = await OkAsync(await CloseAsync(cashier.Client, id));
        Assert.Equal(250000m, Dec(closed["counted_cash"]));
        Assert.Equal(100000m, Dec(closed["float_left"]));
    }

    [Fact]
    public async Task Cancelling_the_closing_reopens_the_session_for_selling_and_forgets_the_count()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "250000.0000");
        Assert.Equal("CASH_SESSION_CLOSED", (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code);

        var reopened = await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"));

        Assert.Equal("OPEN", reopened["status"]!.GetValue<string>());
        Assert.False(reopened["declared"]!.GetValue<bool>());
        Assert.Null(reopened["counted_cash"]);
        Assert.True((await EnsureCanSellAsync(id, cashier.User.Id)).IsSuccess);
        await StartClosingAsync(cashier.Client, id);
        Assert.Equal("NOT_DECLARED", (await FailureAsync(await CloseAsync(cashier.Client, id))).Code);
    }

    [Fact]
    public async Task A_closed_session_is_immutable()
    {
        var (cashier, id) = await ScenarioAsync();
        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000");

        Assert.Equal("SESSION_NOT_OPEN", (await FailureAsync(await StartClosingAsync(cashier.Client, id))).Code);
        Assert.Equal("SESSION_NOT_CLOSING", (await FailureAsync(await DeclareAsync(cashier.Client, id, "1.0000"))).Code);
        Assert.Equal("SESSION_NOT_CLOSING", (await FailureAsync(await CloseAsync(cashier.Client, id))).Code);
        Assert.Equal("SESSION_NOT_CLOSING", (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"))).Code);
        Assert.Equal("SESSION_NOT_OPEN", (await FailureAsync(await MoveAsync(cashier.Client, id, "IN", "1000.0000", "FLOAT_IN"))).Code);
        Assert.Equal("CASH_SESSION_CLOSED", (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code);
        var late = await WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 1000m)]));
        Assert.Equal("CASH_SESSION_CLOSED", late.Error.Code);
    }

    [Fact]
    public async Task Closing_needs_the_close_permission()
    {
        var (cashier, id) = await ScenarioAsync();
        var readOnly = CreateAuthenticatedClient("cash.session.read_own");

        Assert.Equal(HttpStatusCode.Forbidden, (await StartClosingAsync(readOnly, id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await StartClosingAsync(cashier.Client, Guid.CreateVersion7())).StatusCode);
    }

    // ----- what blocks a closing ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Draft_or_parked_sales_block_the_closing_and_are_listed()
    {
        var (cashier, id) = await ScenarioAsync();
        var draft1 = Guid.CreateVersion7();
        var draft2 = Guid.CreateVersion7();
        SalesStub.Blocking[id] = new BlockingSales([draft1, draft2], 0);
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "250000.0000");

        var response = await CloseAsync(cashier.Client, id);

        var problem = await ReadAsync(response);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("OPEN_SALES_PENDING", problem["code"]!.GetValue<string>());
        Assert.Equivalent(new[] { draft1, draft2 }, problem["sale_ids"]!.AsArray().Select(node => node!.GetValue<Guid>()));

        SalesStub.Blocking.Clear();
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(cashier.Client, id)).StatusCode);
    }

    [Fact]
    public async Task Pending_payments_block_the_closing()
    {
        var (cashier, id) = await ScenarioAsync();
        SalesStub.Blocking[id] = new BlockingSales([], 2);
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "250000.0000");

        var response = await CloseAsync(cashier.Client, id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("PENDING_PAYMENTS", problem["code"]!.GetValue<string>());
        Assert.Equal(2, problem["pending_payments"]!.GetValue<int>());
    }

    // ----- the race between selling and start-closing ------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_that_arrives_after_start_closing_gets_CASH_SESSION_CLOSED()
    {
        var (cashier, id) = await ScenarioAsync();

        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(cashier.Client, id)).StatusCode);

        var late = await EnsureCanSellAsync(id, cashier.User.Id);
        Assert.True(late.IsFailure);
        Assert.Equal("CASH_SESSION_CLOSED", late.Error.Code);
    }

    [Fact]
    public async Task Start_closing_waits_for_a_sale_in_flight_and_that_sale_counts_in_the_expected_cash()
    {
        var (cashier, id) = await ScenarioAsync();
        var admin = await CreateAdminClientAsync();

        await using var scope = Services.CreateAsyncScope();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync();
        Assert.True((await scope.ServiceProvider.GetRequiredService<ICashSessionGateway>().EnsureCanSellAsync(id, cashier.User.Id, false)).IsSuccess);
        var recorded = await scope.ServiceProvider.GetRequiredService<ICashLedger>().RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 40000m)]);
        Assert.True(recorded.IsSuccess);

        var closing = StartClosingAsync(cashier.Client, id);
        await Task.Delay(800);
        Assert.False(closing.IsCompleted, "start-closing must wait for the sale in flight");

        await transaction.CommitAsync();
        Assert.Equal(HttpStatusCode.OK, (await closing).StatusCode);

        Assert.Equal("CASH_SESSION_CLOSED", (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "290000.0000"));
        Assert.Equal(290000m, Dec(declared["expected_cash"]));
        Assert.Equal(0m, Dec(declared["cash_difference"]));
        Assert.Equal(290000m, (await ExpectedViaApiAsync(admin, id)));
    }

    [Fact]
    public async Task Sales_racing_start_closing_either_make_it_into_the_count_or_are_refused()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, "0.0000"));

        var sales = Enumerable.Range(0, 12).Select(_ => Task.Run(() => SellInTransactionAsync(id, cashier.User.Id, 1000m))).ToList();
        var closing = Task.Run(async () =>
        {
            await Task.Delay(30);
            return await StartClosingAsync(cashier.Client, id);
        });
        var results = await Task.WhenAll(sales);
        Assert.Equal(HttpStatusCode.OK, (await closing).StatusCode);

        var accepted = results.Count(outcome => outcome.IsSuccess);
        Assert.True((results.Where(outcome => outcome.IsFailure)).All(outcome => outcome.Error.Code == "CASH_SESSION_CLOSED"));
        Assert.Equal(accepted, (await LedgerCountAsync(id, "SALE_PAYMENT")));
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, (accepted * 1000m).ToString("F4", System.Globalization.CultureInfo.InvariantCulture), floatLeft: "0.0000"));
        Assert.Equal(0m, Dec(declared["cash_difference"]));
    }

    private Task<Result> SellInTransactionAsync(Guid sessionId, Guid cashierId, decimal amount) =>
        WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var gate = await sp.GetRequiredService<ICashSessionGateway>().EnsureCanSellAsync(sessionId, cashierId, false);
            if (gate.IsFailure)
            {
                return Result.Failure(gate.Error);
            }

            var recorded = await sp.GetRequiredService<ICashLedger>().RecordSalePaymentsAsync(sessionId, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, amount)]);
            if (recorded.IsFailure)
            {
                return recorded;
            }

            await transaction.CommitAsync();
            return Result.Success();
        });

    // ----- vault drop, method totals, events ----------------------------------------------------------------------------------

    [Fact]
    public async Task Closing_records_the_rest_of_the_cash_as_an_automatic_withdrawal_to_the_vault()
    {
        var (cashier, id) = await ScenarioAsync();

        var closed = await CloseSessionAsync(cashier.Client, id, counted: "249000.0000", floatLeft: "50000.0000");

        var movements = (await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/movements"))["data"]!.AsArray();
        Assert.Equal(2, movements.Count);
        var drop = movements[1]!;
        Assert.Equal("OUT", drop["type"]!.GetValue<string>());
        Assert.Equal("VAULT_DROP", drop["reason_code"]!.GetValue<string>());
        Assert.Equal(199000m, Dec(drop["amount"]));
        Assert.True(drop["is_automatic"]!.GetValue<bool>());
        Assert.Equal(1, (await LedgerCountAsync(id, "VAULT_DROP")));
        Assert.Equal(199000m, Dec(closed["summary"]!["vault_drops"]));
        Assert.Equal(50000m, Dec(closed["float_left"]));
    }

    [Fact]
    public async Task Leaving_the_whole_count_in_the_drawer_records_no_withdrawal()
    {
        var (cashier, id) = await ScenarioAsync();

        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000", floatLeft: "250000.0000");

        Assert.Equal(0, (await LedgerCountAsync(id, "VAULT_DROP")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements WHERE is_automatic")));
    }

    [Fact]
    public async Task Non_cash_methods_are_counted_by_voucher_total_and_stored_at_closing()
    {
        var (cashier, id) = await ScenarioAsync();
        await SellByCardAsync(id, 15700m);
        await SellByCardAsync(id, 4300m);
        await StartClosingAsync(cashier.Client, id);

        var declared = await OkAsync(await DeclareAsync(
            cashier.Client,
            id,
            "250000.0000",
            methodCounts: new[] { new { method_id = PaymentMethodIds.Card, amount = "19000.0000" }, new { method_id = PaymentMethodIds.Transfer, amount = "0.0000" } }));

        var card = declared["methods"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "card")!;
        Assert.Equal(20000m, Dec(card["expected_amount"]));
        Assert.Equal(19000m, Dec(card["counted_amount"]));
        Assert.Equal(-1000m, Dec(card["difference"]));
        await CloseAsync(cashier.Client, id);

        Assert.Equal(3, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", id))));
        Assert.Equal(-1000m, (await ScalarAsync<decimal>("SELECT difference FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", id), ("m", PaymentMethodIds.Card))));
        Assert.Equal(0m, (await ScalarAsync<decimal>("SELECT difference FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", id), ("m", PaymentMethodIds.Cash))));
    }

    [Fact]
    public async Task The_declaration_rejects_unknown_methods_and_the_cash_method()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        Assert.Equal(HttpStatusCode.BadRequest, (await DeclareAsync(cashier.Client, id, "250000.0000", methodCounts: new[] { new { method_id = Guid.CreateVersion7(), amount = "1.0000" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeclareAsync(cashier.Client, id, "250000.0000", methodCounts: new[] { new { method_id = PaymentMethodIds.Cash, amount = "1.0000" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeclareAsync(cashier.Client, id, "250000.0000", floatLeft: "999999.0000")).StatusCode);
        Assert.Contains((await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { float_left = "1.0000" })).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
    }

    [Fact]
    public async Task The_cash_can_be_declared_by_denomination()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var response = await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { breakdown = new[] { new { value = "100000", count = 2 }, new { value = "50000", count = 1 } }, float_left = "50000.0000" });
        var declared = await OkAsync(response);

        Assert.Equal(250000m, Dec(declared["counted_cash"]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { counted_cash = "10.0000", breakdown = new[] { new { value = "100000", count = 2 } } })).StatusCode);
        var closed = await OkAsync(await CloseAsync(cashier.Client, id));
        Assert.Equal(2, closed["closing_breakdown"]!["100000"]!.GetValue<int>());
    }

    [Fact]
    public async Task Closing_publishes_the_events_and_a_difference_event_only_when_there_is_one()
    {
        var (cashier, id) = await ScenarioAsync();
        await CloseSessionAsync(cashier.Client, id, counted: "249000.0000");

        Assert.Equal(1, (await OutboxCountAsync("cash_session.closed")));
        Assert.Equal(1, (await OutboxCountAsync("cash_session.difference_detected")));
        Assert.Equal(1, (await AuditCountAsync("cash.session.closed")));
        Assert.Contains("-1000", (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'cash_session.difference_detected'"))!);

        var secondId = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, "250000.0000", note: "Fondo ajustado"));
        await CloseSessionAsync(cashier.Client, secondId, counted: "250000.0000");
        Assert.Equal(2, (await OutboxCountAsync("cash_session.closed")));
        Assert.Equal(1, (await OutboxCountAsync("cash_session.difference_detected")));
    }

    // ----- Z report -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_z_report_lists_the_totals_by_method_taxes_discounts_voids_movements_and_the_ticket_range()
    {
        var (cashier, id) = await ScenarioAsync();
        await SellByCardAsync(id, 15700m);
        var other = Guid.CreateVersion7();
        SalesStub.Summaries[id] = new SalesSessionSummary(
            12,
            402800m,
            5200m,
            [new SessionTaxLine("IVA 19%", 0.19m, 100000m, 19000m), new SessionTaxLine("IVA 5%", 0.05m, 20000m, 1000m)],
            1,
            3500m,
            "A-00000001",
            "A-00000012",
            [new CashierSales(cashier.User.Id, 10, 300000m), new CashierSales(other, 2, 102800m)]);
        await CloseSessionAsync(cashier.Client, id, counted: "249000.0000", methodCounts: new[] { new { method_id = PaymentMethodIds.Card, amount = "15700.0000" } });

        var report = await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report");

        Assert.Equal("COP", report["currency"]!.GetValue<string>());
        Assert.Equal("Tienda de Prueba SAS", report["business"]!["legal_name"]!.GetValue<string>());
        Assert.Equal("800197268-4", report["business"]!["tax_id"]!.GetValue<string>());
        Assert.Equal(1, report["session"]!["number"]!.GetValue<long>());
        Assert.Equal(cashier.User.Id, report["session"]!["opened_by"]!.GetValue<Guid>());
        Assert.Equal("Caja 1", report["session"]!["register_name"]!.GetValue<string>());

        var cash = report["cash"]!;
        Assert.Equal(100000m, Dec(cash["opening_float"]));
        Assert.Equal(350000m, Dec(cash["cash_sales"]));
        Assert.Equal(200000m, Dec(cash["movements_out"]));
        Assert.Equal(250000m, Dec(cash["expected_cash"]));
        Assert.Equal(249000m, Dec(cash["counted_cash"]));
        Assert.Equal(-1000m, Dec(cash["cash_difference"]));
        Assert.Equal(199000m, Dec(cash["vault_drop"]));
        Assert.Equal(50000m, Dec(cash["float_left"]));

        var methods = report["methods"]!.AsArray();
        Assert.Equal(2, methods.Count);
        Assert.Equal(250000m, Dec(methods.Single(node => node!["code"]!.GetValue<string>() == "cash")!["expected_amount"]));
        Assert.Equal(15700m, Dec(methods.Single(node => node!["code"]!.GetValue<string>() == "card")!["counted_amount"]));

        var sales = report["sales"]!;
        Assert.Equal(12, sales["sales_count"]!.GetValue<int>());
        Assert.Equal(402800m, Dec(sales["gross_total"]));
        Assert.Equal(5200m, Dec(sales["discounts_total"]));
        Assert.Equal(2, sales["taxes"]!.AsArray().Count);
        Assert.Equal(19000m, Dec(sales["taxes"]![0]!["tax_amount"]));
        Assert.Equal(1, sales["voids_count"]!.GetValue<int>());
        Assert.Equal("A-00000001", sales["first_ticket_number"]!.GetValue<string>());
        Assert.Equal("A-00000012", sales["last_ticket_number"]!.GetValue<string>());
        Assert.Equal(2, sales["sold_by_cashier"]!.AsArray().Count);

        var movements = report["movements"]!.AsArray();
        Assert.Equal(2, movements.Count);
        Assert.Equal("VAULT_DROP", movements[0]!["reason_code"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_z_report_is_a_pdf_when_asked_for_with_the_accept_header()
    {
        var (cashier, id) = await ScenarioAsync();
        SalesStub.Summaries[id] = new SalesSessionSummary(3, 50000m, 0m, [new SessionTaxLine("IVA 19%", 0.19m, 42017m, 7983m)], 0, 0m, "A-1", "A-3", []);
        await CloseSessionAsync(cashier.Client, id, counted: "249000.0000");

        var response = await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report", accept: "application/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public async Task The_z_report_only_exists_for_a_closed_session_and_follows_the_visibility_rules()
    {
        var (cashier, id) = await ScenarioAsync();
        var other = await CreateCashierClientAsync();

        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), (await FailureAsync(await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report"))));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{Guid.CreateVersion7()}/z-report")).StatusCode);

        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000");
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}/z-report")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(await CreateAdminClientAsync(), $"/api/v1/cash-sessions/{id}/z-report")).StatusCode);
    }

    [Fact]
    public async Task A_supervisor_can_run_the_whole_closing_of_a_cashiers_session()
    {
        var (cashier, id) = await ScenarioAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var closed = await CloseSessionAsync(supervisor, id, counted: "250000.0000");

        Assert.Equal("CLOSED", closed["status"]!.GetValue<string>());
        Assert.NotEqual(closed["closed_by"]!.GetValue<Guid>(), cashier.User.Id);
    }
}
