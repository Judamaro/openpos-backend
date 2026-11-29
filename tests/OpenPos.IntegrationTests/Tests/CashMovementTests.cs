// SPDX-License-Identifier: AGPL-3.0-or-later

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
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var movement = await ReadAsync(response);

        Assert.Equal(1, movement["number"]!.GetValue<int>());
        Assert.Equal("OUT", movement["type"]!.GetValue<string>());
        Assert.Equal(200000m, Dec(movement["amount"]));
        Assert.Equal("VAULT_DROP", movement["reason_code"]!.GetValue<string>());
        Assert.False(movement["reversed"]!.GetValue<bool>());
        Assert.Equal(cashier.User.Id, movement["created_by"]!.GetValue<Guid>());
        Assert.Null(movement["authorized_by"]);
        Assert.Equal(250000m, (await ExpectedViaApiAsync(admin, id)));
        Assert.Equal(1, (await LedgerCountAsync(id, "MOVEMENT_OUT")));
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

        Assert.Equal(new[] { 1, 2, 3 }, numbers);
        var list = await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/movements");
        Assert.Equal(new[] { 1, 2, 3 }, list["data"]!.AsArray().Select(node => node!["number"]!.GetValue<int>()).ToArray());
    }

    [Fact]
    public async Task Money_put_in_raises_the_expected_cash()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 0);

        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "IN", "25000.0000", "FLOAT_IN")).StatusCode);

        Assert.Equal(125000m, (await ExpectedViaApiAsync(admin, id)));
    }

    [Fact]
    public async Task A_withdrawal_larger_than_the_expected_cash_is_insufficient_cash()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 20000m);

        var response = await MoveAsync(cashier.Client, id, "OUT", "120001.0000", "SUPPLIER_PAYMENT");

        Assert.Equal((HttpStatusCode.Conflict, "INSUFFICIENT_CASH"), (await FailureAsync(response)));
        Assert.Equal(120000m, (await ExpectedViaApiAsync(admin, id)));
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "120000.0000", "SUPPLIER_PAYMENT")).StatusCode);
        Assert.Equal(0m, (await ExpectedViaApiAsync(admin, id)));
    }

    [Fact]
    public async Task Concurrent_withdrawals_cannot_overdraw_the_drawer()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync(cashSales: 0);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => MoveAsync(cashier.Client, id, "OUT", "30000.0000", "PETTY_EXPENSE")));

        Assert.Equal(3, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(10000m, (await ExpectedViaApiAsync(admin, id)));
        Assert.Equal(3, (await ScalarAsync<int>("SELECT max(number) FROM cash.cash_movements WHERE session_id = @s", ("s", id))));
    }

    [Fact]
    public async Task A_withdrawal_above_the_threshold_needs_the_approval_of_a_supervisor()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "1000000.0000");

        var refused = await MoveAsync(cashier.Client, id, "OUT", "600000.0000", "VAULT_DROP");

        var problem = await ReadAsync(refused);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("CASH_MOVEMENT_APPROVAL_REQUIRED", problem["code"]!.GetValue<string>());
        Assert.Equal(500000m, Dec(problem["threshold"]));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements")));
        Assert.Equal("cash.movement.approve", (await DeniedAuditAsync("CASH_MOVEMENT_APPROVAL_REQUIRED"))!["permission"]!.GetValue<string>());

        // Exactly at the threshold it is still the cashier's call.
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "500000.0000", "VAULT_DROP")).StatusCode);
    }

    [Fact]
    public async Task A_supervisor_override_authorizes_a_large_withdrawal_once()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "2000000.0000");
        var supervisor = await CreateUserAsync("supervisor");
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "cash.movement.approve");

        var response = await MoveAsync(cashier.Client, id, "OUT", "900000.0000", "VAULT_DROP", overrideToken: token);

        var movement = await OkAsync(response, HttpStatusCode.Created);
        Assert.Equal(supervisor.Id, movement["authorized_by"]!.GetValue<Guid>());
        Assert.Equal(cashier.User.Id, movement["created_by"]!.GetValue<Guid>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'cash.movement.recorded' AND authorized_by = @s", ("s", supervisor.Id))));

        var reused = await MoveAsync(cashier.Client, id, "OUT", "900000.0000", "VAULT_DROP", overrideToken: token);
        Assert.Equal("OVERRIDE_INVALID", (await FailureAsync(reused)).Code);
    }

    [Fact]
    public async Task A_supervisor_does_not_need_an_override_for_a_large_withdrawal()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "2000000.0000");
        var (supervisor, user) = await CreateSupervisorClientAsync();

        var movement = await OkAsync(await MoveAsync(supervisor, id, "OUT", "800000.0000", "VAULT_DROP"), HttpStatusCode.Created);

        Assert.Equal(user.Id, movement["authorized_by"]!.GetValue<Guid>());
        Assert.NotEqual(user.Id, cashier.User.Id);
    }

    [Fact]
    public async Task The_approval_threshold_is_configured_per_register()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0);
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { withdrawal_approval_threshold = 30000 })).StatusCode);

        Assert.Equal("CASH_MOVEMENT_APPROVAL_REQUIRED", (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "40000.0000", "PETTY_EXPENSE"))).Code);
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "30000.0000", "PETTY_EXPENSE")).StatusCode);
    }

    [Fact]
    public async Task Movements_need_an_open_session()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        await StartClosingAsync(cashier.Client, id);

        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"), (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "PETTY_EXPENSE"))));
        Assert.Equal(HttpStatusCode.NotFound, (await MoveAsync(cashier.Client, Guid.CreateVersion7(), "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode);
    }

    [Fact]
    public async Task The_reason_catalog_is_enforced()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();

        Assert.Equal("REASON_REQUIRED", (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", null))).Code);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "REASON_REQUIRED"), (await FailureAsync(await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "OTHER"))));
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "OTHER", "Taxi para entrega")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "NOPE")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await MoveAsync(cashier.Client, id, "IN", "1000.0000", "VAULT_DROP")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "FLOAT_IN")).StatusCode);
        Assert.Contains((await MoveAsync(cashier.Client, id, "OUT", "0.0000", "VAULT_DROP")).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
        Assert.Contains((await MoveAsync(cashier.Client, id, "OUT", "-5.0000", "VAULT_DROP")).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
    }

    [Fact]
    public async Task A_supplier_payment_can_link_the_document_it_pays()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var order = Guid.CreateVersion7();

        var movement = await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "45000.0000", "SUPPLIER_PAYMENT", "Factura 123", referenceType: "PURCHASE_ORDER", referenceId: order), HttpStatusCode.Created);

        Assert.Equal("PURCHASE_ORDER", movement["reference_type"]!.GetValue<string>());
        Assert.Equal(order, movement["reference_id"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.BadRequest, (await MoveAsync(cashier.Client, id, "OUT", "1000.0000", "SUPPLIER_PAYMENT", referenceType: "PURCHASE_ORDER")).StatusCode);
    }

    [Fact]
    public async Task A_movement_is_idempotent_with_the_same_key()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync();
        var key = Guid.NewGuid().ToString();

        var first = await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE", idempotencyKey: key);
        var replay = await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE", idempotencyKey: key);
        var other = await MoveAsync(cashier.Client, id, "OUT", "99000.0000", "PETTY_EXPENSE", idempotencyKey: key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(IdOf(await ReadAsync(first)), IdOf(await ReadAsync(replay)));
        Assert.Equal("IDEMPOTENCY_CONFLICT", (await FailureAsync(other)).Code);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements")));
        Assert.Equal(440000m, (await ExpectedViaApiAsync(admin, id)));
    }

    [Fact]
    public async Task Recording_a_movement_publishes_the_event_and_is_audited()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();

        await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE");

        Assert.Equal(1, (await OutboxCountAsync("cash.movement_recorded")));
        Assert.Equal(1, (await AuditCountAsync("cash.movement.recorded")));
    }

    // ----- reversal -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reversing_a_movement_records_the_inverse_and_marks_the_original_reversed()
    {
        var (cashier, id, admin) = await OpenWithSalesAsync();
        var original = await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP"), HttpStatusCode.Created);

        var reversal = await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{IdOf(original)}/reverse", new { note = "Se registró por error" }), HttpStatusCode.Created);

        Assert.Equal("IN", reversal["type"]!.GetValue<string>());
        Assert.Equal(200000m, Dec(reversal["amount"]));
        Assert.Equal(IdOf(original), reversal["reverses_id"]!.GetValue<Guid>());
        Assert.Equal(2, reversal["number"]!.GetValue<int>());
        Assert.Contains("Se registró por error", reversal["note"]!.GetValue<string>());
        Assert.Equal(450000m, (await ExpectedViaApiAsync(admin, id)));

        var list = (await GetOkAsync(cashier.Client, $"/api/v1/cash-sessions/{id}/movements"))["data"]!.AsArray();
        var first = list.Single(node => node!["number"]!.GetValue<int>() == 1)!;
        Assert.True(first["reversed"]!.GetValue<bool>());
        Assert.Equal(IdOf(reversal), first["reversed_by_id"]!.GetValue<Guid>());
        Assert.False(list.Single(node => node!["number"]!.GetValue<int>() == 2)!["reversed"]!.GetValue<bool>());
        Assert.Equal(1, (await AuditCountAsync("cash.movement.reversed")));
    }

    [Fact]
    public async Task A_movement_can_only_be_reversed_once_and_a_reversal_cannot_be_reversed()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var original = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));
        var reversal = IdOf(await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse"), HttpStatusCode.Created));

        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse"))));
        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{reversal}/reverse"))));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(cashier.Client, $"/api/v1/cash-movements/{Guid.CreateVersion7()}/reverse")).StatusCode);
    }

    [Fact]
    public async Task Two_simultaneous_reversals_of_one_movement_record_a_single_inverse()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var original = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(cashier.Client, $"/api/v1/cash-movements/{original}/reverse")));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_movements WHERE reverses_id = @o", ("o", original))));
    }

    [Fact]
    public async Task Reversing_an_income_that_was_already_spent_is_insufficient_cash()
    {
        var (cashier, id, _) = await OpenWithSalesAsync(cashSales: 0, openingFloat: "0.0000");
        var income = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "IN", "50000.0000", "FLOAT_IN"), HttpStatusCode.Created));
        await MoveAsync(cashier.Client, id, "OUT", "40000.0000", "PETTY_EXPENSE");

        Assert.Equal((HttpStatusCode.Conflict, "INSUFFICIENT_CASH"), (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{income}/reverse"))));
    }

    [Fact]
    public async Task The_movements_of_a_closed_session_cannot_be_reversed()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        var movement = IdOf(await OkAsync(await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE"), HttpStatusCode.Created));
        await CloseSessionAsync(cashier.Client, id, counted: "440000.0000");

        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"), (await FailureAsync(await PostAsync(cashier.Client, $"/api/v1/cash-movements/{movement}/reverse"))));
    }

    // ----- append-only --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_application_role_can_insert_and_read_but_not_change_the_ledger_or_the_movements()
    {
        var (cashier, id, _) = await OpenWithSalesAsync();
        await MoveAsync(cashier.Client, id, "OUT", "10000.0000", "PETTY_EXPENSE");

        foreach (var table in new[] { "cash_session_entries", "cash_movements" })
        {
            Assert.True((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'INSERT')", ("t", "cash." + table))));
            Assert.True((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'SELECT')", ("t", "cash." + table))));
            Assert.False((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'UPDATE')", ("t", "cash." + table))));
            Assert.False((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', @t, 'DELETE')", ("t", "cash." + table))));
        }

        Assert.True((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'cash.cash_sessions', 'UPDATE')")));
    }

    [Fact]
    public async Task A_cashier_cannot_operate_the_session_of_another_cashier()
    {
        var (_, id, _) = await OpenWithSalesAsync();
        var other = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await MoveAsync(other.Client, id, "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}/movements")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await StartClosingAsync(other.Client, id)).StatusCode);
    }

    [Fact]
    public async Task Recording_a_movement_needs_the_movement_permission()
    {
        var (_, id, _) = await OpenWithSalesAsync();
        var readOnly = CreateAuthenticatedClient("cash.session.read_own");

        Assert.Equal(HttpStatusCode.Forbidden, (await MoveAsync(readOnly, id, "OUT", "1000.0000", "PETTY_EXPENSE")).StatusCode);
    }
}
