// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Cash.Contracts;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.SharedKernel.Results;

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
        (await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP")).StatusCode.ShouldBe(HttpStatusCode.Created);
        return (cashier, id);
    }

    // ----- tolerance and approval -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_shortage_within_the_tolerance_closes_without_approval_and_produces_the_z_report()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "249000.0000", floatLeft: "50000.0000"));
        Dec(declared["expected_cash"]).ShouldBe(250000m);
        Dec(declared["cash_difference"]).ShouldBe(-1000m);
        declared["out_of_tolerance"]!.GetValue<bool>().ShouldBeFalse();
        Dec(declared["vault_drop"]).ShouldBe(199000m);

        var closed = await OkAsync(await CloseAsync(cashier.Client, id));

        closed["status"]!.GetValue<string>().ShouldBe("CLOSED");
        Dec(closed["expected_cash"]).ShouldBe(250000m);
        Dec(closed["counted_cash"]).ShouldBe(249000m);
        Dec(closed["cash_difference"]).ShouldBe(-1000m);
        closed["approved_by"].ShouldBeNull();
        closed["closed_by"]!.GetValue<Guid>().ShouldBe(cashier.User.Id);

        var report = await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report");
        Dec(report["cash"]!["expected_cash"]).ShouldBe(250000m);
        Dec(report["cash"]!["cash_difference"]).ShouldBe(-1000m);
        report["cash"]!["out_of_tolerance"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task A_shortage_beyond_the_tolerance_needs_a_note_and_the_authorization_of_a_supervisor()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "235000.0000"));
        Dec(declared["cash_difference"]).ShouldBe(-15000m);
        declared["out_of_tolerance"]!.GetValue<bool>().ShouldBeTrue();

        (await FailureAsync(await CloseAsync(cashier.Client, id))).ShouldBe((HttpStatusCode.Forbidden, "DIFFERENCE_APPROVAL_REQUIRED"));
        (await FailureAsync(await CloseAsync(cashier.Client, id, note: "Billete roto"))).ShouldBe((HttpStatusCode.Forbidden, "DIFFERENCE_APPROVAL_REQUIRED"));
        (await GetSessionAsync(await CreateAdminClientAsync(), id))["status"]!.GetValue<string>().ShouldBe("CLOSING");

        var supervisor = await CreateUserAsync("supervisor");
        var withoutNote = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.difference.approve");
        (await FailureAsync(await CloseAsync(cashier.Client, id, overrideToken: withoutNote))).ShouldBe((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"));

        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.difference.approve");
        var closed = await OkAsync(await CloseAsync(cashier.Client, id, note: "Billete roto", overrideToken: token));

        closed["status"]!.GetValue<string>().ShouldBe("CLOSED");
        closed["approved_by"]!.GetValue<Guid>().ShouldBe(supervisor.Id);
        closed["closing_note"]!.GetValue<string>().ShouldBe("Billete roto");
        Dec(closed["cash_difference"]).ShouldBe(-15000m);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'cash.session.closed' AND authorized_by = @s", ("s", supervisor.Id))).ShouldBe(1);
        (await FailureAsync(await CloseAsync(cashier.Client, id, note: "x", overrideToken: token))).Code.ShouldBe("SESSION_NOT_CLOSING");
    }

    [Fact]
    public async Task An_override_for_another_permission_does_not_approve_the_difference()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "235000.0000");
        var supervisor = await CreateUserAsync("supervisor");
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.movement.approve");

        (await FailureAsync(await CloseAsync(cashier.Client, id, note: "x", overrideToken: token))).Code.ShouldBe("OVERRIDE_INVALID");
    }

    [Fact]
    public async Task A_supervisor_can_close_a_session_beyond_the_tolerance_on_their_own_authority()
    {
        var (cashier, id) = await ScenarioAsync();
        var (supervisor, user) = await CreateSupervisorClientAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "265000.0000");

        (await FailureAsync(await CloseAsync(supervisor, id))).ShouldBe((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"));
        var closed = await OkAsync(await CloseAsync(supervisor, id, note: "Sobrante sin explicación"));

        Dec(closed["cash_difference"]).ShouldBe(15000m);
        closed["approved_by"]!.GetValue<Guid>().ShouldBe(user.Id);
        closed["closed_by"]!.GetValue<Guid>().ShouldBe(user.Id);
    }

    [Fact]
    public async Task The_tolerance_is_the_one_the_session_opened_with()
    {
        var (cashier, id) = await ScenarioAsync();
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { closing_tolerance = "0.0000" }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "249000.0000");

        (await CloseAsync(cashier.Client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_stricter_tolerance_turns_a_small_difference_into_an_approval()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { closing_tolerance = "500.0000" }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "99000.0000");

        (await FailureAsync(await CloseAsync(cashier.Client, id))).Code.ShouldBe("DIFFERENCE_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task A_surplus_is_a_difference_too()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "260000.0000"));

        Dec(declared["cash_difference"]).ShouldBe(10000m);
        declared["out_of_tolerance"]!.GetValue<bool>().ShouldBeTrue();
        (await FailureAsync(await CloseAsync(cashier.Client, id))).Code.ShouldBe("DIFFERENCE_APPROVAL_REQUIRED");
    }

    // ----- the state machine --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_closing_steps_must_follow_the_order()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));

        (await FailureAsync(await DeclareAsync(cashier.Client, id, "100000.0000"))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"));
        (await FailureAsync(await CloseAsync(cashier.Client, id))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"));
        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_CLOSING"));

        (await StartClosingAsync(cashier.Client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await FailureAsync(await StartClosingAsync(cashier.Client, id))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"));
        (await FailureAsync(await CloseAsync(cashier.Client, id))).ShouldBe((HttpStatusCode.Conflict, "NOT_DECLARED"));
    }

    [Fact]
    public async Task The_count_can_be_declared_again_while_closing_and_the_last_one_counts()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var first = await OkAsync(await DeclareAsync(cashier.Client, id, "200000.0000"));
        var second = await OkAsync(await DeclareAsync(cashier.Client, id, "250000.0000", floatLeft: "100000.0000"));

        Dec(first["cash_difference"]).ShouldBe(-50000m);
        Dec(second["cash_difference"]).ShouldBe(0m);
        var closed = await OkAsync(await CloseAsync(cashier.Client, id));
        Dec(closed["counted_cash"]).ShouldBe(250000m);
        Dec(closed["float_left"]).ShouldBe(100000m);
    }

    [Fact]
    public async Task Cancelling_the_closing_reopens_the_session_for_selling_and_forgets_the_count()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "250000.0000");
        (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code.ShouldBe("CASH_SESSION_CLOSED");

        var reopened = await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"));

        reopened["status"]!.GetValue<string>().ShouldBe("OPEN");
        reopened["declared"]!.GetValue<bool>().ShouldBeFalse();
        reopened["counted_cash"].ShouldBeNull();
        (await EnsureCanSellAsync(id, cashier.User.Id)).IsSuccess.ShouldBeTrue();
        await StartClosingAsync(cashier.Client, id);
        (await FailureAsync(await CloseAsync(cashier.Client, id))).Code.ShouldBe("NOT_DECLARED");
    }

    [Fact]
    public async Task A_closed_session_is_immutable()
    {
        var (cashier, id) = await ScenarioAsync();
        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000");

        (await FailureAsync(await StartClosingAsync(cashier.Client, id))).Code.ShouldBe("SESSION_NOT_OPEN");
        (await FailureAsync(await DeclareAsync(cashier.Client, id, "1.0000"))).Code.ShouldBe("SESSION_NOT_CLOSING");
        (await FailureAsync(await CloseAsync(cashier.Client, id))).Code.ShouldBe("SESSION_NOT_CLOSING");
        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/cancel-closing"))).Code.ShouldBe("SESSION_NOT_CLOSING");
        (await FailureAsync(await MoveAsync(cashier.Client, id, "IN", "1000.0000", "FLOAT_IN"))).Code.ShouldBe("SESSION_NOT_OPEN");
        (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code.ShouldBe("CASH_SESSION_CLOSED");
        var late = await WithLedgerAsync(l => l.RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 1000m)]));
        late.Error.Code.ShouldBe("CASH_SESSION_CLOSED");
    }

    [Fact]
    public async Task Closing_needs_the_close_permission()
    {
        var (cashier, id) = await ScenarioAsync();
        var readOnly = CreateAuthenticatedClient("cash.session.read_own");

        (await StartClosingAsync(readOnly, id)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await StartClosingAsync(cashier.Client, Guid.CreateVersion7())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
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
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        problem["code"]!.GetValue<string>().ShouldBe("OPEN_SALES_PENDING");
        problem["sale_ids"]!.AsArray().Select(n => n!.GetValue<Guid>()).ShouldBe([draft1, draft2], ignoreOrder: true);

        SalesStub.Blocking.Clear();
        (await CloseAsync(cashier.Client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pending_payments_block_the_closing()
    {
        var (cashier, id) = await ScenarioAsync();
        SalesStub.Blocking[id] = new BlockingSales([], 2);
        await StartClosingAsync(cashier.Client, id);
        await DeclareAsync(cashier.Client, id, "250000.0000");

        var response = await CloseAsync(cashier.Client, id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await ReadAsync(response);
        problem["code"]!.GetValue<string>().ShouldBe("PENDING_PAYMENTS");
        problem["pending_payments"]!.GetValue<int>().ShouldBe(2);
    }

    // ----- the race between selling and start-closing ------------------------------------------------------------------------

    [Fact]
    public async Task A_sale_that_arrives_after_start_closing_gets_CASH_SESSION_CLOSED()
    {
        var (cashier, id) = await ScenarioAsync();

        (await StartClosingAsync(cashier.Client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var late = await EnsureCanSellAsync(id, cashier.User.Id);
        late.IsFailure.ShouldBeTrue();
        late.Error.Code.ShouldBe("CASH_SESSION_CLOSED");
    }

    [Fact]
    public async Task Start_closing_waits_for_a_sale_in_flight_and_that_sale_counts_in_the_expected_cash()
    {
        var (cashier, id) = await ScenarioAsync();
        var admin = await CreateAdminClientAsync();

        await using var scope = Services.CreateAsyncScope();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync();
        (await scope.ServiceProvider.GetRequiredService<ICashSessionGateway>().EnsureCanSellAsync(id, cashier.User.Id, false)).IsSuccess.ShouldBeTrue();
        var recorded = await scope.ServiceProvider.GetRequiredService<ICashLedger>().RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 40000m)]);
        recorded.IsSuccess.ShouldBeTrue();

        var closing = StartClosingAsync(cashier.Client, id);
        await Task.Delay(800);
        closing.IsCompleted.ShouldBeFalse("start-closing must wait for the sale in flight");

        await transaction.CommitAsync();
        (await closing).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await EnsureCanSellAsync(id, cashier.User.Id)).Error.Code.ShouldBe("CASH_SESSION_CLOSED");
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, "290000.0000"));
        Dec(declared["expected_cash"]).ShouldBe(290000m);
        Dec(declared["cash_difference"]).ShouldBe(0m);
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(290000m);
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
        (await closing).StatusCode.ShouldBe(HttpStatusCode.OK);

        var accepted = results.Count(r => r.IsSuccess);
        results.Where(r => r.IsFailure).ShouldAllBe(r => r.Error.Code == "CASH_SESSION_CLOSED");
        (await LedgerCountAsync(id, "SALE_PAYMENT")).ShouldBe(accepted);
        var declared = await OkAsync(await DeclareAsync(cashier.Client, id, (accepted * 1000m).ToString("F4", System.Globalization.CultureInfo.InvariantCulture), floatLeft: "0.0000"));
        Dec(declared["cash_difference"]).ShouldBe(0m);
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
        movements.Count.ShouldBe(2);
        var drop = movements[1]!;
        drop["type"]!.GetValue<string>().ShouldBe("OUT");
        drop["reason_code"]!.GetValue<string>().ShouldBe("VAULT_DROP");
        Dec(drop["amount"]).ShouldBe(199000m);
        drop["is_automatic"]!.GetValue<bool>().ShouldBeTrue();
        (await LedgerCountAsync(id, "VAULT_DROP")).ShouldBe(1);
        Dec(closed["summary"]!["vault_drops"]).ShouldBe(199000m);
        Dec(closed["float_left"]).ShouldBe(50000m);
    }

    [Fact]
    public async Task Leaving_the_whole_count_in_the_drawer_records_no_withdrawal()
    {
        var (cashier, id) = await ScenarioAsync();

        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000", floatLeft: "250000.0000");

        (await LedgerCountAsync(id, "VAULT_DROP")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements WHERE is_automatic")).ShouldBe(0);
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

        var card = declared["methods"]!.AsArray().Single(m => m!["code"]!.GetValue<string>() == "card")!;
        Dec(card["expected_amount"]).ShouldBe(20000m);
        Dec(card["counted_amount"]).ShouldBe(19000m);
        Dec(card["difference"]).ShouldBe(-1000m);
        await CloseAsync(cashier.Client, id);

        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_session_method_totals WHERE session_id = @s", ("s", id))).ShouldBe(3);
        (await ScalarAsync<decimal>("SELECT difference FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", id), ("m", PaymentMethodIds.Card))).ShouldBe(-1000m);
        (await ScalarAsync<decimal>("SELECT difference FROM cash.cash_session_method_totals WHERE session_id = @s AND payment_method_id = @m", ("s", id), ("m", PaymentMethodIds.Cash))).ShouldBe(0m);
    }

    [Fact]
    public async Task The_declaration_rejects_unknown_methods_and_the_cash_method()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        (await DeclareAsync(cashier.Client, id, "250000.0000", methodCounts: new[] { new { method_id = Guid.CreateVersion7(), amount = "1.0000" } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await DeclareAsync(cashier.Client, id, "250000.0000", methodCounts: new[] { new { method_id = PaymentMethodIds.Cash, amount = "1.0000" } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await DeclareAsync(cashier.Client, id, "250000.0000", floatLeft: "999999.0000")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { float_left = "1.0000" })).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task The_cash_can_be_declared_by_denomination()
    {
        var (cashier, id) = await ScenarioAsync();
        await StartClosingAsync(cashier.Client, id);

        var response = await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { breakdown = new[] { new { value = "100000", count = 2 }, new { value = "50000", count = 1 } }, float_left = "50000.0000" });
        var declared = await OkAsync(response);

        Dec(declared["counted_cash"]).ShouldBe(250000m);
        (await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/declare", new { counted_cash = "10.0000", breakdown = new[] { new { value = "100000", count = 2 } } })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var closed = await OkAsync(await CloseAsync(cashier.Client, id));
        closed["closing_breakdown"]!["100000"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public async Task Closing_publishes_the_events_and_a_difference_event_only_when_there_is_one()
    {
        var (cashier, id) = await ScenarioAsync();
        await CloseSessionAsync(cashier.Client, id, counted: "249000.0000");

        (await OutboxCountAsync("cash_session.closed")).ShouldBe(1);
        (await OutboxCountAsync("cash_session.difference_detected")).ShouldBe(1);
        (await AuditCountAsync("cash.session.closed")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'cash_session.difference_detected'"))!.ShouldContain("-1000");

        var secondId = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, "250000.0000", note: "Fondo ajustado"));
        await CloseSessionAsync(cashier.Client, secondId, counted: "250000.0000");
        (await OutboxCountAsync("cash_session.closed")).ShouldBe(2);
        (await OutboxCountAsync("cash_session.difference_detected")).ShouldBe(1);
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

        report["currency"]!.GetValue<string>().ShouldBe("COP");
        report["business"]!["legal_name"]!.GetValue<string>().ShouldBe("Tienda de Prueba SAS");
        report["business"]!["tax_id"]!.GetValue<string>().ShouldBe("800197268-4");
        report["session"]!["number"]!.GetValue<long>().ShouldBe(1);
        report["session"]!["opened_by"]!.GetValue<Guid>().ShouldBe(cashier.User.Id);
        report["session"]!["register_name"]!.GetValue<string>().ShouldBe("Caja 1");

        var cash = report["cash"]!;
        Dec(cash["opening_float"]).ShouldBe(100000m);
        Dec(cash["cash_sales"]).ShouldBe(350000m);
        Dec(cash["movements_out"]).ShouldBe(200000m);
        Dec(cash["expected_cash"]).ShouldBe(250000m);
        Dec(cash["counted_cash"]).ShouldBe(249000m);
        Dec(cash["cash_difference"]).ShouldBe(-1000m);
        Dec(cash["vault_drop"]).ShouldBe(199000m);
        Dec(cash["float_left"]).ShouldBe(50000m);

        var methods = report["methods"]!.AsArray();
        methods.Count.ShouldBe(2);
        Dec(methods.Single(m => m!["code"]!.GetValue<string>() == "cash")!["expected_amount"]).ShouldBe(250000m);
        Dec(methods.Single(m => m!["code"]!.GetValue<string>() == "card")!["counted_amount"]).ShouldBe(15700m);

        var sales = report["sales"]!;
        sales["sales_count"]!.GetValue<int>().ShouldBe(12);
        Dec(sales["gross_total"]).ShouldBe(402800m);
        Dec(sales["discounts_total"]).ShouldBe(5200m);
        sales["taxes"]!.AsArray().Count.ShouldBe(2);
        Dec(sales["taxes"]![0]!["tax_amount"]).ShouldBe(19000m);
        sales["voids_count"]!.GetValue<int>().ShouldBe(1);
        sales["first_ticket_number"]!.GetValue<string>().ShouldBe("A-00000001");
        sales["last_ticket_number"]!.GetValue<string>().ShouldBe("A-00000012");
        sales["sold_by_cashier"]!.AsArray().Count.ShouldBe(2);

        var movements = report["movements"]!.AsArray();
        movements.Count.ShouldBe(2);
        movements[0]!["reason_code"]!.GetValue<string>().ShouldBe("VAULT_DROP");
    }

    [Fact]
    public async Task The_z_report_is_a_pdf_when_asked_for_with_the_accept_header()
    {
        var (cashier, id) = await ScenarioAsync();
        SalesStub.Summaries[id] = new SalesSessionSummary(3, 50000m, 0m, [new SessionTaxLine("IVA 19%", 0.19m, 42017m, 7983m)], 0, 0m, "A-1", "A-3", []);
        await CloseSessionAsync(cashier.Client, id, counted: "249000.0000");

        var response = await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report", accept: "application/pdf");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Length.ShouldBeGreaterThan(1000);
        System.Text.Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
    }

    [Fact]
    public async Task The_z_report_only_exists_for_a_closed_session_and_follows_the_visibility_rules()
    {
        var (cashier, id) = await ScenarioAsync();
        var other = await CreateCashierClientAsync();

        (await FailureAsync(await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/z-report"))).ShouldBe((HttpStatusCode.Conflict, "INVALID_STATE"));
        (await GetAsync(cashier.Client, $"/api/v1/cash-sessions/{Guid.CreateVersion7()}/z-report")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await CloseSessionAsync(cashier.Client, id, counted: "250000.0000");
        (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}/z-report")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(await CreateAdminClientAsync(), $"/api/v1/cash-sessions/{id}/z-report")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_supervisor_can_run_the_whole_closing_of_a_cashiers_session()
    {
        var (cashier, id) = await ScenarioAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var closed = await CloseSessionAsync(supervisor, id, counted: "250000.0000");

        closed["status"]!.GetValue<string>().ShouldBe("CLOSED");
        cashier.User.Id.ShouldNotBe(closed["closed_by"]!.GetValue<Guid>());
    }
}
