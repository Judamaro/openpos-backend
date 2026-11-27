// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using OpenPos.IntegrationTests.Infrastructure;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAJ-04: cash movements in and out of the drawer, their reasons, limits, approval and reversal.</summary>
public sealed class CashMovementTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    private async Task<(CashierSession Cashier, Guid SessionId, HttpClient Admin)> OpenWithSalesAsync(decimal cashSales = 350000m, string openingFloat = Fondo)
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, openingFloat));
        if (cashSales > 0)
        {
            await SellAsync(id, cashSales);
        }

        return (cashier, id, admin);
    }

    [Fact]
    public async Task A_withdrawal_to_the_vault_is_recorded_and_lowers_the_expected_cash()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync();

        var response = await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP", "Retiro de la tarde");
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var movement = await ReadAsync(response);

        movement["number"]!.GetValue<int>().ShouldBe(1);
        movement["type"]!.GetValue<string>().ShouldBe("OUT");
        Dec(movement["amount"]).ShouldBe(200000m);
        movement["reason_code"]!.GetValue<string>().ShouldBe("VAULT_DROP");
        movement["reversed"]!.GetValue<bool>().ShouldBeFalse();
        movement["created_by"]!.GetValue<Guid>().ShouldBe(cashier.User.Id);
        movement["authorized_by"].ShouldBeNull();
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(250000m);
        (await LedgerCountAsync(id, "MOVEMENT_OUT")).ShouldBe(1);
    }

    [Fact]
    public async Task Movements_are_numbered_per_session_for_the_printable_voucher()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();

        var numbers = new List<int>();
        foreach (var (type, reason) in new[] { ("OUT", "SUPPLIER_PAYMENT"), ("IN", "FLOAT_IN"), ("OUT", "PETTY_EXPENSE") })
        {
            numbers.Add((await OkAsync(await MoveAsync(cashier.Client, id, type, "1000.0000", reason), HttpStatusCode.Created))["number"]!.GetValue<int>());
        }

        numbers.ShouldBe([1, 2, 3]);
        var list = await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/movements");
        list["data"]!.AsArray().Select(m => m!["number"]!.GetValue<int>()).ToArray().ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task Money_put_in_raises_the_expected_cash()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 0);

        (await MoveAsync(cashier.Client, id, "IN", "25000.0000", "FLOAT_IN")).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await ExpectedViaApiAsync(admin, id)).ShouldBe(125000m);
    }

    [Fact]
    public async Task A_withdrawal_larger_than_the_expected_cash_is_insufficient_cash()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 20000m);

        var response = await MoveAsync(cashier.Client, id, "OUT", "120001.0000", "SUPPLIER_PAYMENT");

        (await FailureAsync(response)).ShouldBe((HttpStatusCode.Conflict, "INSUFFICIENT_CASH"));
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(120000m);
        (await MoveAsync(cashier.Client, id, "OUT", "120000.0000", "SUPPLIER_PAYMENT")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(0m);
    }

    [Fact]
    public async Task Concurrent_withdrawals_cannot_overdraw_the_drawer()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 0);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => MoveAsync(cashier.Client, id, "OUT", "30000.0000", "PETTY_EXPENSE")));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(3);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(3);
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(10000m);
        (await ScalarAsync<int>("SELECT max(number) FROM cash.cash_movements WHERE session_id = @s", ("s", id))).ShouldBe(3);
    }

    [Fact]
    public async Task A_withdrawal_above_the_threshold_needs_the_approval_of_a_supervisor()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "1000000.0000");

        var refused = await MoveAsync(cashier.Client, id, "OUT", "600000.0000", "VAULT_DROP");

        var problem = await ReadAsync(refused);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        problem["code"]!.GetValue<string>().ShouldBe("CASH_MOVEMENT_APPROVAL_REQUIRED");
        Dec(problem["threshold"]).ShouldBe(500000m);
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements")).ShouldBe(0);

        // Exactly at the threshold it is still the cashier's call.
        (await MoveAsync(cashier.Client, id, "OUT", "500000.0000", "VAULT_DROP")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_supervisor_override_authorizes_a_large_withdrawal_once()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "2000000.0000");
        var supervisor = await CreateUserAsync("supervisor");
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.movement.approve");

        var response = await MoveAsync(cashier.Client, id, "OUT", "900000.0000", "VAULT_DROP", overrideToken: token);

        var movement = await OkAsync(response, HttpStatusCode.Created);
        movement["authorized_by"]!.GetValue<Guid>().ShouldBe(supervisor.Id);
        movement["created_by"]!.GetValue<Guid>().ShouldBe(cashier.User.Id);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'cash.movement.recorded' AND authorized_by = @s", ("s", supervisor.Id))).ShouldBe(1);

        var reused = await MoveAsync(cashier.Client, id, "OUT", "900000.0000", "VAULT_DROP", overrideToken: token);
        (await FailureAsync(reused)).Code.ShouldBe("OVERRIDE_INVALID");
    }

    [Fact]
    public async Task A_supervisor_does_not_need_an_override_for_a_large_withdrawal()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "2000000.0000");
        var (supervisor, user) = await CreateSupervisorClientAsync();

        var movement = await OkAsync(await MoveAsync(supervisor, id, "OUT", "800000.0000", "VAULT_DROP"), HttpStatusCode.Created);

        movement["authorized_by"]!.GetValue<Guid>().ShouldBe(user.Id);
        cashier.User.Id.ShouldNotBe(user.Id);
    }

    [Fact]
    public async Task The_approval_threshold_is_configured_per_register()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0);
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { withdrawal_approval_threshold = 30000 }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "40000.0000", "PETTY_EXPENSE"))).Code.ShouldBe("CASH_MOVEMENT_APPROVAL_REQUIRED");
        (await MoveAsync(cashier.Client, id, "OUT", "30000.0000", "PETTY_EXPENSE")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Movements_need_an_open_session()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        await StartClosingAsync(cashier.Client, id);

        (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "PETTY_EXPENSE"))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"));
        (await MoveAsync(cashier.Client, Guid.CreateVersion7(), "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_reason_catalog_is_enforced()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();

        (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", null))).Code.ShouldBe("REASON_REQUIRED");
        (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "OTHER"))).ShouldBe((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"));
        (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "OTHER", "Taxi para entrega")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "NOPE")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MoveAsync(cashier.Client, id, "IN", "1000.0000", "VAULT_DROP")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "FLOAT_IN")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MoveAsync(cashier.Client, id, "OUT", "0.0000", "VAULT_DROP")).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
        (await MoveAsync(cashier.Client, id, "OUT", "-5.0000", "VAULT_DROP")).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_supplier_payment_can_link_the_document_it_pays()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var order = Guid.CreateVersion7();

        var movement = await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "45000.0000", "SUPPLIER_PAYMENT", "Factura 123", referenceType: "PURCHASE_ORDER", referenceId: order), HttpStatusCode.Created);

        movement["reference_type"]!.GetValue<string>().ShouldBe("PURCHASE_ORDER");
        movement["reference_id"]!.GetValue<Guid>().ShouldBe(order);
        (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "SUPPLIER_PAYMENT", referenceType: "PURCHASE_ORDER")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_movement_is_idempotent_with_the_same_key()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync();
        var key = Guid.NewGuid().ToString();

        var first = await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE", idempotencyKey: key);
        var replay = await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE", idempotencyKey: key);
        var other = await MoveAsync(cashier.Client, id, "OUT", "99000.0000", "PETTY_EXPENSE", idempotencyKey: key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        IdOf(await ReadAsync(replay)).ShouldBe(IdOf(await ReadAsync(first)));
        (await FailureAsync(other)).Code.ShouldBe("IDEMPOTENCY_CONFLICT");
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements")).ShouldBe(1);
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(440000m);
    }

    [Fact]
    public async Task Recording_a_movement_publishes_the_event_and_is_audited()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();

        await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE");

        (await OutboxCountAsync("cash.movement_recorded")).ShouldBe(1);
        (await AuditCountAsync("cash.movement.recorded")).ShouldBe(1);
    }

    // ----- reversal -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reversing_a_movement_records_the_inverse_and_marks_the_original_reversed()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync();
        var original = await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP"), HttpStatusCode.Created);

        var reversal = await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{IdOf(original)}/reverse", new { note = "Se registró por error" }), HttpStatusCode.Created);

        reversal["type"]!.GetValue<string>().ShouldBe("IN");
        Dec(reversal["amount"]).ShouldBe(200000m);
        reversal["reverses_id"]!.GetValue<Guid>().ShouldBe(IdOf(original));
        reversal["number"]!.GetValue<int>().ShouldBe(2);
        reversal["note"]!.GetValue<string>().ShouldContain("Se registró por error");
        (await ExpectedViaApiAsync(admin, id)).ShouldBe(450000m);

        var list = (await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/movements"))["data"]!.AsArray();
        var first = list.Single(m => m!["number"]!.GetValue<int>() == 1)!;
        first["reversed"]!.GetValue<bool>().ShouldBeTrue();
        first["reversed_by_id"]!.GetValue<Guid>().ShouldBe(IdOf(reversal));
        list.Single(m => m!["number"]!.GetValue<int>() == 2)!["reversed"]!.GetValue<bool>().ShouldBeFalse();
        (await AuditCountAsync("cash.movement.reversed")).ShouldBe(1);
    }

    [Fact]
    public async Task A_movement_can_only_be_reversed_once_and_a_reversal_cannot_be_reversed()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var original = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));
        var reversal = IdOf(await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse"), HttpStatusCode.Created));

        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse"))).ShouldBe((HttpStatusCode.Conflict, "INVALID_STATE"));
        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{reversal}/reverse"))).ShouldBe((HttpStatusCode.Conflict, "INVALID_STATE"));
        (await PostAsync(cashier.Client, $"/api/v1/cash-movements/{Guid.CreateVersion7()}/reverse")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Two_simultaneous_reversals_of_one_movement_record_a_single_inverse()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var original = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse")));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(3);
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements WHERE reverses_id = @o", ("o", original))).ShouldBe(1);
    }

    [Fact]
    public async Task Reversing_an_income_that_was_already_spent_is_insufficient_cash()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "0.0000");
        var income = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "IN", "50000.0000", "FLOAT_IN"), HttpStatusCode.Created));
        await MoveAsync(cashier.Client, id, "OUT", "40000.0000", "PETTY_EXPENSE");

        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{income}/reverse"))).ShouldBe((HttpStatusCode.Conflict, "INSUFFICIENT_CASH"));
    }

    [Fact]
    public async Task The_movements_of_a_closed_session_cannot_be_reversed()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var movement = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));
        await CloseSessionAsync(cashier.Client, id, counted: "440000.0000");

        (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{movement}/reverse"))).ShouldBe((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"));
    }

    // ----- append-only --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_application_role_can_insert_and_read_but_not_change_the_ledger_or_the_movements()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE");

        foreach (var table in new[] { "cash_session_entries", "cash_movements" })
        {
            (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'INSERT')", ("t", "cash." + table))).ShouldBeTrue();
            (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'SELECT')", ("t", "cash." + table))).ShouldBeTrue();
            (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'UPDATE')", ("t", "cash." + table))).ShouldBeFalse();
            (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'DELETE')", ("t", "cash." + table))).ShouldBeFalse();
        }

        (await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'cash.cash_sessions', 'UPDATE')")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_cashier_cannot_operate_the_session_of_another_cashier()
    {
        var (_, id, _) = await OpenWithSalesAsync();
        var other = await CreateCashierClientAsync();

        (await MoveAsync(other.Client, id, "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}/movements")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await StartClosingAsync(other.Client, id)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Recording_a_movement_needs_the_movement_permission()
    {
        var (_, id, _) = await OpenWithSalesAsync();
        var readOnly = CreateAuthenticatedClient("cash.session.read_own");

        (await MoveAsync(readOnly, id, "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
