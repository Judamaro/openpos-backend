// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Cash.Contracts;
using OpenPos.SharedKernel;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAJ-01: opening a cash session (float, breakdown, suggested float, shared use, concurrency) and the live summary.</summary>
public sealed class CashSessionTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    [Fact]
    public async Task A_cashier_opens_the_session_of_the_register_with_a_float()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        session["status"]!.GetValue<string>().ShouldBe("OPEN");
        session["register_id"]!.GetValue<Guid>().ShouldBe(cashier.RegisterId);
        session["branch_id"]!.GetValue<Guid>().ShouldBe(cashier.BranchId);
        session["opened_by"]!.GetValue<Guid>().ShouldBe(cashier.User.Id);
        session["number"]!.GetValue<long>().ShouldBe(1);
        Dec(session["opening_float"]).ShouldBe(100000m);
        session["currency"]!.GetValue<string>().ShouldBe("COP");
        session["allow_shared"]!.GetValue<bool>().ShouldBeFalse();
        session["blind_close"]!.GetValue<bool>().ShouldBeTrue();
        Dec(session["closing_tolerance"]).ShouldBe(2000m);
        session["suggested_float"].ShouldBeNull();
    }

    [Fact]
    public async Task Opening_publishes_the_event_and_is_audited()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        (await OutboxCountAsync("cash_session.opened")).ShouldBe(1);
        (await AuditCountAsync("cash.session.opened")).ShouldBe(1);
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'cash_session.opened'");
        payload!.ShouldContain(IdOf(session).ToString());
    }

    [Fact]
    public async Task The_float_can_be_given_as_a_breakdown_by_denomination()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null, breakdown: new[] { new { value = "50000", count = 1 }, new { value = "20000", count = 2 }, new { value = "1000", count = 5 } });

        Dec(session["opening_float"]).ShouldBe(95000m);
        session["opening_breakdown"]!["50000"]!.GetValue<int>().ShouldBe(1);
        session["opening_breakdown"]!["20000"]!.GetValue<int>().ShouldBe(2);
        session["opening_breakdown"]!["1000"]!.GetValue<int>().ShouldBe(5);
    }

    [Fact]
    public async Task A_breakdown_that_does_not_add_up_is_a_breakdown_mismatch()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await TryOpenAsync(cashier.Client, cashier.RegisterId, "100000.0000", breakdown: new[] { new { value = "50000", count = 1 } });

        (await FailureAsync(response)).ShouldBe((HttpStatusCode.UnprocessableEntity, "BREAKDOWN_MISMATCH"));
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")).ShouldBe(0);
    }

    [Fact]
    public async Task A_value_that_is_not_a_denomination_of_the_currency_is_rejected()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await TryOpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null, breakdown: new[] { new { value = "7777", count = 1 } });

        var problem = await ReadAsync(response);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        problem["errors"]![0]!["code"]!.GetValue<string>().ShouldBe("invalid_denomination");
    }

    [Fact]
    public async Task The_denominations_of_the_currency_are_published_for_the_count_screen()
    {
        var cashier = await CreateCashierClientAsync();

        var body = await GetOkAsync(cashier.Client, "/api/v1/currencies/COP/denominations");

        body.ToJsonString().ShouldContain("100000");
    }

    [Fact]
    public async Task The_float_or_a_breakdown_is_required_and_cannot_be_negative()
    {
        var cashier = await CreateCashierClientAsync();

        (await TryOpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await TryOpenAsync(cashier.Client, cashier.RegisterId, "-5.0000")).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
        (await PostAsync(cashier.Client, "/api/v1/cash-sessions", new { opening_float = "1.0000" })).StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
        (await TryOpenAsync(cashier.Client, Guid.CreateVersion7())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_suggested_float_is_what_the_previous_closing_left_in_the_drawer()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await OpenAsync(cashier.Client, cashier.RegisterId);
        await CloseSessionAsync(cashier.Client, IdOf(first), counted: "100000.0000", floatLeft: "60000.0000");

        var none = await GetAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");
        none.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Dec((await ReadAsync(none))["suggested_float"]).ShouldBe(60000m);

        var second = await OpenAsync(cashier.Client, cashier.RegisterId, "60000.0000");
        Dec(second["suggested_float"]).ShouldBe(60000m);
        second["number"]!.GetValue<long>().ShouldBe(2);
    }

    [Fact]
    public async Task A_float_that_differs_from_the_suggested_one_needs_a_note()
    {
        var cashier = await CreateCashierClientAsync();
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000", floatLeft: "60000.0000");

        (await FailureAsync(await TryOpenAsync(cashier.Client, cashier.RegisterId, "80000.0000"))).ShouldBe((HttpStatusCode.UnprocessableEntity, "OPENING_NOTE_REQUIRED"));

        var session = await OpenAsync(cashier.Client, cashier.RegisterId, "80000.0000", note: "Se agregaron 20000 de la caja menor");
        session["opening_note"]!.GetValue<string>().ShouldBe("Se agregaron 20000 de la caja menor");
        Dec(session["suggested_float"]).ShouldBe(60000m);
    }

    [Fact]
    public async Task The_opening_difference_threshold_of_the_register_decides_when_a_note_is_needed()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { opening_difference_threshold = "5000.0000" }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000", floatLeft: "60000.0000");

        var within = await OpenAsync(cashier.Client, cashier.RegisterId, "63000.0000");

        within["opening_note"].ShouldBeNull();
    }

    [Fact]
    public async Task Two_simultaneous_openings_of_the_register_give_one_session_and_one_conflict()
    {
        var first = await CreateCashierClientAsync();
        var second = await CreateCashierClientAsync();

        var responses = await Task.WhenAll(TryOpenAsync(first.Client, first.RegisterId), TryOpenAsync(second.Client, second.RegisterId));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var loser = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await ReadAsync(loser);
        problem["code"]!.GetValue<string>().ShouldBe("SESSION_ALREADY_OPEN");
        var winner = responses.Single(r => r.StatusCode == HttpStatusCode.Created);
        problem["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(await ReadAsync(winner)));
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")).ShouldBe(1);
    }

    [Fact]
    public async Task Many_simultaneous_openings_still_give_exactly_one_session()
    {
        var admin = await CreateAdminClientAsync();
        var setup = await CompleteSetupAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => TryOpenAsync(admin, setup.RegisterId)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(7);
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE status IN ('OPEN', 'CLOSING')")).ShouldBe(1);
    }

    [Fact]
    public async Task A_second_opening_names_the_existing_session()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var again = await TryOpenAsync(cashier.Client, cashier.RegisterId);

        var problem = await ReadAsync(again);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        problem["code"]!.GetValue<string>().ShouldBe("SESSION_ALREADY_OPEN");
        problem["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(session));
    }

    [Fact]
    public async Task The_database_itself_allows_one_open_or_closing_session_per_register()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);
        await StartClosingAsync(cashier.Client, IdOf(session));

        var duplicate = async () => await ExecuteSqlAsync(
            """
            INSERT INTO cash.cash_sessions (id, register_id, branch_id, number, status, opened_by, opened_at, opening_float, allow_shared, blind_close, closing_tolerance, declared_method_counts, created_at, updated_at, version)
            VALUES (gen_random_uuid(), @r, @b, 99, 'OPEN', @u, now(), 0, false, true, 0, '[]', now(), now(), 1)
            """,
            ("r", cashier.RegisterId),
            ("b", cashier.BranchId),
            ("u", cashier.User.Id));

        var ex = await Should.ThrowAsync<PostgresException>(duplicate);
        ex.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task A_closed_session_lets_the_register_open_a_new_one()
    {
        var cashier = await CreateCashierClientAsync();
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000");

        (await TryOpenAsync(cashier.Client, cashier.RegisterId, "50000.0000", note: "ok")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_current_session_of_a_register_is_found_while_it_is_open_or_closing()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var current = await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");
        IdOf(current).ShouldBe(IdOf(session));

        await StartClosingAsync(cashier.Client, IdOf(session));
        (await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session"))["status"]!.GetValue<string>().ShouldBe("CLOSING");
    }

    [Fact]
    public async Task The_live_summary_shows_the_ledger_arithmetic_to_a_supervisor()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 350000m);
        await SellAsync(id, 11900m, tendered: 50000m, change: 38100m);
        await SellByCardAsync(id, 15700m);
        (await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var live = await GetSessionAsync(admin, id);

        var summary = live["summary"]!;
        Dec(summary["opening_float"]).ShouldBe(100000m);
        Dec(summary["cash_sales"]).ShouldBe(361900m);
        Dec(summary["movements_out"]).ShouldBe(200000m);
        Dec(summary["expected_cash"]).ShouldBe(261900m);
        var card = live["method_totals"]!.AsArray().Single(m => m!["code"]!.GetValue<string>() == "card")!;
        Dec(card["expected_amount"]).ShouldBe(15700m);
    }

    [Fact]
    public async Task With_blind_close_the_expected_amounts_are_hidden_from_the_cashier_until_the_session_is_closed()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 50000m);

        var hidden = await GetSessionAsync(cashier.Client, id);
        hidden["expected_hidden"]!.GetValue<bool>().ShouldBeTrue();
        hidden["summary"].ShouldBeNull();
        hidden["expected_cash"].ShouldBeNull();
        hidden["method_totals"]!.AsArray().ShouldBeEmpty();

        await StartClosingAsync(cashier.Client, id);
        (await GetSessionAsync(cashier.Client, id))["expected_hidden"]!.GetValue<bool>().ShouldBeTrue();
        (await GetSessionAsync(admin, id))["expected_hidden"]!.GetValue<bool>().ShouldBeFalse();

        await DeclareAsync(cashier.Client, id, "150000.0000");
        await CloseAsync(cashier.Client, id);
        var closed = await GetSessionAsync(cashier.Client, id);
        closed["expected_hidden"]!.GetValue<bool>().ShouldBeFalse();
        Dec(closed["expected_cash"]).ShouldBe(150000m);
        Dec(closed["cash_difference"]).ShouldBe(0m);
    }

    [Fact]
    public async Task Without_blind_close_the_cashier_sees_the_expected_amounts()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { blind_close = false }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 50000m);

        var live = await GetSessionAsync(cashier.Client, id);

        live["expected_hidden"]!.GetValue<bool>().ShouldBeFalse();
        Dec(live["summary"]!["expected_cash"]).ShouldBe(150000m);
    }

    [Fact]
    public async Task Another_cashier_cannot_see_a_session_that_is_not_shared_but_a_supervisor_can()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(supervisor, $"/api/v1/cash-sessions/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(owner.Client, $"/api/v1/cash-sessions/{Guid.CreateVersion7()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Opening_needs_the_open_permission_and_a_terminal_only_opens_its_own_register()
    {
        var setup = await CompleteSetupAsync();
        var nobody = CreateAuthenticatedClient(PermissionCodes.CashSessionReadOwn);

        (await TryOpenAsync(nobody, setup.RegisterId)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await TryOpenAsync(Client, setup.RegisterId)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Opening_is_idempotent_with_the_same_key()
    {
        var cashier = await CreateCashierClientAsync();
        var key = Guid.NewGuid().ToString();

        var first = await TryOpenAsync(cashier.Client, cashier.RegisterId, idempotencyKey: key);
        var replay = await TryOpenAsync(cashier.Client, cashier.RegisterId, idempotencyKey: key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        IdOf(await ReadAsync(replay)).ShouldBe(IdOf(await ReadAsync(first)));
        (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")).ShouldBe(1);
    }

    // ----- the gateway Sales passes through ----------------------------------------------------------------------------------

    [Fact]
    public async Task Sales_find_the_open_session_of_a_register_through_the_gateway()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var found = await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetOpenSessionForRegisterAsync(cashier.RegisterId));
        var byId = await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetSessionAsync(IdOf(session)));

        found.ShouldNotBeNull();
        found.Id.ShouldBe(IdOf(session));
        found.OpenedBy.ShouldBe(cashier.User.Id);
        found.Status.ShouldBe(CashSessionState.Open);
        found.AllowShared.ShouldBeFalse();
        byId!.RegisterId.ShouldBe(cashier.RegisterId);
        (await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetOpenSessionForRegisterAsync(Guid.CreateVersion7()))).ShouldBeNull();
    }

    [Fact]
    public async Task The_opener_can_sell_and_an_unknown_session_is_NO_OPEN_CASH_SESSION()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));

        (await EnsureCanSellAsync(id, cashier.User.Id)).IsSuccess.ShouldBeTrue();
        (await EnsureCanSellAsync(Guid.CreateVersion7(), cashier.User.Id)).Error.Code.ShouldBe("NO_OPEN_CASH_SESSION");
    }

    [Fact]
    public async Task Another_cashier_cannot_sell_in_a_session_that_is_not_shared()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        var result = await EnsureCanSellAsync(id, other.User.Id, canUseShared: true);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("FORBIDDEN");
    }

    [Fact]
    public async Task A_shared_session_accepts_cashiers_that_hold_the_shared_use_permission()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        (await PutAsync(admin, $"/api/v1/registers/{owner.RegisterId}/cash-settings", new { allow_shared_session = true }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await OpenAsync(owner.Client, owner.RegisterId);
        var id = IdOf(session);

        session["allow_shared"]!.GetValue<bool>().ShouldBeTrue();
        (await EnsureCanSellAsync(id, other.User.Id, canUseShared: true)).IsSuccess.ShouldBeTrue();
        (await EnsureCanSellAsync(id, other.User.Id, canUseShared: false)).Error.Code.ShouldBe("FORBIDDEN");
        (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_shared_setting_is_a_snapshot_of_the_moment_the_session_opened()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        (await PutAsync(admin, $"/api/v1/registers/{owner.RegisterId}/cash-settings", new { allow_shared_session = true }, null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await EnsureCanSellAsync(id, other.User.Id, canUseShared: true)).IsFailure.ShouldBeTrue();
    }
}
