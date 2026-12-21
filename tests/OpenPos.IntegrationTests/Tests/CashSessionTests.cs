// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAJ-01: opening a cash session (float, breakdown, suggested float, shared use, concurrency) and the live summary.</summary>
public sealed class CashSessionTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    [Fact]
    public async Task A_cashier_opens_the_session_of_the_register_with_a_float()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        Assert.Equal("OPEN", session["status"]!.GetValue<string>());
        Assert.Equal(cashier.RegisterId, session["register_id"]!.GetValue<Guid>());
        Assert.Equal(cashier.BranchId, session["branch_id"]!.GetValue<Guid>());
        Assert.Equal(cashier.User.Id, session["opened_by"]!.GetValue<Guid>());
        Assert.Equal(1, session["number"]!.GetValue<long>());
        Assert.Equal(100000m, Dec(session["opening_float"]));
        Assert.Equal("COP", session["currency"]!.GetValue<string>());
        Assert.False(session["allow_shared"]!.GetValue<bool>());
        Assert.True(session["blind_close"]!.GetValue<bool>());
        Assert.Equal(2000m, Dec(session["closing_tolerance"]));
        Assert.Null(session["suggested_float"]);
    }

    [Fact]
    public async Task The_session_carries_the_register_name_for_a_cashier_of_a_register_that_never_sold()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var register = await GetOkAsync(admin, $"/api/v1/registers/{cashier.RegisterId}");

        var opened = await OpenAsync(cashier.Client, cashier.RegisterId);
        var current = await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");

        Assert.False(string.IsNullOrEmpty(register["name"]!.GetValue<string>()));
        Assert.Equal(register["name"]!.GetValue<string>(), opened["register_name"]!.GetValue<string>());
        Assert.Equal(register["name"]!.GetValue<string>(), current["register_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Current_session_returns_the_new_name_after_the_register_is_renamed()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        await OpenAsync(cashier.Client, cashier.RegisterId);
        var register = await GetOkAsync(admin, $"/api/v1/registers/{cashier.RegisterId}");
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/registers/{cashier.RegisterId}") { Content = JsonContent.Create(new { name = "Caja renombrada" }, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{register["version"]!.GetValue<int>()}\"");
        await OkAsync(await admin.SendAsync(request));

        var current = await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");

        Assert.Equal("Caja renombrada", current["register_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Opening_publishes_the_event_and_is_audited()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        Assert.Equal(1, (await OutboxCountAsync("cash_session.opened")));
        Assert.Equal(1, (await AuditCountAsync("cash.session.opened")));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'cash_session.opened'");
        Assert.Contains(IdOf(session).ToString(), payload!);
    }

    [Fact]
    public async Task The_float_can_be_given_as_a_breakdown_by_denomination()
    {
        var cashier = await CreateCashierClientAsync();

        var session = await OpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null, breakdown: new[] { new { value = "50000", count = 1 }, new { value = "20000", count = 2 }, new { value = "1000", count = 5 } });

        Assert.Equal(95000m, Dec(session["opening_float"]));
        Assert.Equal(1, session["opening_breakdown"]!["50000"]!.GetValue<int>());
        Assert.Equal(2, session["opening_breakdown"]!["20000"]!.GetValue<int>());
        Assert.Equal(5, session["opening_breakdown"]!["1000"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_breakdown_that_does_not_add_up_is_a_breakdown_mismatch()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await TryOpenAsync(cashier.Client, cashier.RegisterId, "100000.0000", breakdown: new[] { new { value = "50000", count = 1 } });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BREAKDOWN_MISMATCH"), (await FailureAsync(response)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")));
    }

    [Fact]
    public async Task A_value_that_is_not_a_denomination_of_the_currency_is_rejected()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await TryOpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null, breakdown: new[] { new { value = "7777", count = 1 } });

        var problem = await ReadAsync(response);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_denomination", problem["errors"]![0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_denominations_of_the_currency_are_published_for_the_count_screen()
    {
        var cashier = await CreateCashierClientAsync();

        var body = await GetOkAsync(cashier.Client, "/api/v1/currencies/COP/denominations");

        Assert.Contains("\"100000.0000\"", body.ToJsonString());
    }

    [Fact]
    public async Task The_float_or_a_breakdown_is_required_and_cannot_be_negative()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await TryOpenAsync(cashier.Client, cashier.RegisterId, openingFloat: null)).StatusCode);
        Assert.Contains((await TryOpenAsync(cashier.Client, cashier.RegisterId, "-5.0000")).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
        Assert.Contains((await PostAsync(cashier.Client, "/api/v1/cash-sessions", new { opening_float = "1.0000" })).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
        Assert.Equal(HttpStatusCode.NotFound, (await TryOpenAsync(cashier.Client, Guid.CreateVersion7())).StatusCode);
    }

    [Fact]
    public async Task The_suggested_float_is_what_the_previous_closing_left_in_the_drawer()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await OpenAsync(cashier.Client, cashier.RegisterId);
        await CloseSessionAsync(cashier.Client, IdOf(first), counted: "100000.0000", floatLeft: "60000.0000");

        var none = await GetAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Equal(60000m, Dec((await ReadAsync(none))["suggested_float"]));

        var second = await OpenAsync(cashier.Client, cashier.RegisterId, "60000.0000");
        Assert.Equal(60000m, Dec(second["suggested_float"]));
        Assert.Equal(2, second["number"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_float_that_differs_from_the_suggested_one_needs_a_note()
    {
        var cashier = await CreateCashierClientAsync();
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000", floatLeft: "60000.0000");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "OPENING_NOTE_REQUIRED"), (await FailureAsync(await TryOpenAsync(cashier.Client, cashier.RegisterId, "80000.0000"))));

        var session = await OpenAsync(cashier.Client, cashier.RegisterId, "80000.0000", note: "Se agregaron 20000 de la caja menor");
        Assert.Equal("Se agregaron 20000 de la caja menor", session["opening_note"]!.GetValue<string>());
        Assert.Equal(60000m, Dec(session["suggested_float"]));
    }

    [Fact]
    public async Task The_opening_difference_threshold_of_the_register_decides_when_a_note_is_needed()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { opening_difference_threshold = "5000.0000" })).StatusCode);
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000", floatLeft: "60000.0000");

        var within = await OpenAsync(cashier.Client, cashier.RegisterId, "63000.0000");

        Assert.Null(within["opening_note"]);
    }

    [Fact]
    public async Task Two_simultaneous_openings_of_the_register_give_one_session_and_one_conflict()
    {
        var first = await CreateCashierClientAsync();
        var second = await CreateCashierClientAsync();

        var responses = await Task.WhenAll(TryOpenAsync(first.Client, first.RegisterId), TryOpenAsync(second.Client, second.RegisterId));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        var loser = responses.Single(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict);
        var problem = await ReadAsync(loser);
        Assert.Equal("SESSION_ALREADY_OPEN", problem["code"]!.GetValue<string>());
        var winner = responses.Single(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created);
        Assert.Equal(IdOf(await ReadAsync(winner)), problem["existing_id"]!.GetValue<Guid>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")));
    }

    [Fact]
    public async Task Many_simultaneous_openings_still_give_exactly_one_session()
    {
        var admin = await CreateAdminClientAsync();
        var setup = await CompleteSetupAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => TryOpenAsync(admin, setup.RegisterId)));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions WHERE status IN ('OPEN', 'CLOSING')")));
    }

    [Fact]
    public async Task A_second_opening_names_the_existing_session()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var again = await TryOpenAsync(cashier.Client, cashier.RegisterId);

        var problem = await ReadAsync(again);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("SESSION_ALREADY_OPEN", problem["code"]!.GetValue<string>());
        Assert.Equal(IdOf(session), problem["existing_id"]!.GetValue<Guid>());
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

        var ex = await Assert.ThrowsAsync<PostgresException>(duplicate);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
    }

    [Fact]
    public async Task A_closed_session_lets_the_register_open_a_new_one()
    {
        var cashier = await CreateCashierClientAsync();
        await CloseSessionAsync(cashier.Client, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), counted: "100000.0000");

        Assert.Equal(HttpStatusCode.Created, (await TryOpenAsync(cashier.Client, cashier.RegisterId, "50000.0000", note: "ok")).StatusCode);
    }

    [Fact]
    public async Task The_current_session_of_a_register_is_found_while_it_is_open_or_closing()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var current = await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session");
        Assert.Equal(IdOf(session), IdOf(current));

        await StartClosingAsync(cashier.Client, IdOf(session));
        Assert.Equal("CLOSING", (await GetOkAsync(cashier.Client, $"/api/v1/registers/{cashier.RegisterId}/current-session"))["status"]!.GetValue<string>());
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
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(cashier.Client, id, "OUT", "200000.0000", "VAULT_DROP")).StatusCode);

        var live = await GetSessionAsync(admin, id);

        var summary = live["summary"]!;
        Assert.Equal(100000m, Dec(summary["opening_float"]));
        Assert.Equal(361900m, Dec(summary["cash_sales"]));
        Assert.Equal(200000m, Dec(summary["movements_out"]));
        Assert.Equal(261900m, Dec(summary["expected_cash"]));
        var card = live["method_totals"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "card")!;
        Assert.Equal(15700m, Dec(card["expected_amount"]));
    }

    [Fact]
    public async Task With_blind_close_the_expected_amounts_are_hidden_from_the_cashier_until_the_session_is_closed()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 50000m);

        var hidden = await GetSessionAsync(cashier.Client, id);
        Assert.True(hidden["expected_hidden"]!.GetValue<bool>());
        Assert.Null(hidden["summary"]);
        Assert.Null(hidden["expected_cash"]);
        Assert.Empty(hidden["method_totals"]!.AsArray());

        await StartClosingAsync(cashier.Client, id);
        Assert.True((await GetSessionAsync(cashier.Client, id))["expected_hidden"]!.GetValue<bool>());
        Assert.False((await GetSessionAsync(admin, id))["expected_hidden"]!.GetValue<bool>());

        await DeclareAsync(cashier.Client, id, "150000.0000");
        await CloseAsync(cashier.Client, id);
        var closed = await GetSessionAsync(cashier.Client, id);
        Assert.False(closed["expected_hidden"]!.GetValue<bool>());
        Assert.Equal(150000m, Dec(closed["expected_cash"]));
        Assert.Equal(0m, Dec(closed["cash_difference"]));
    }

    [Fact]
    public async Task Without_blind_close_the_cashier_sees_the_expected_amounts()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{cashier.RegisterId}/cash-settings", new { blind_close = false })).StatusCode);
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellAsync(id, 50000m);

        var live = await GetSessionAsync(cashier.Client, id);

        Assert.False(live["expected_hidden"]!.GetValue<bool>());
        Assert.Equal(150000m, Dec(live["summary"]!["expected_cash"]));
    }

    [Fact]
    public async Task Another_cashier_cannot_see_a_session_that_is_not_shared_but_a_supervisor_can()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(supervisor, $"/api/v1/cash-sessions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(owner.Client, $"/api/v1/cash-sessions/{Guid.CreateVersion7()}")).StatusCode);
    }

    [Fact]
    public async Task Opening_needs_the_open_permission_and_a_terminal_only_opens_its_own_register()
    {
        var setup = await CompleteSetupAsync();
        var nobody = CreateAuthenticatedClient(PermissionCodes.CashSessionReadOwn);

        Assert.Equal(HttpStatusCode.Forbidden, (await TryOpenAsync(nobody, setup.RegisterId)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TryOpenAsync(Client, setup.RegisterId)).StatusCode);
    }

    [Fact]
    public async Task Opening_is_idempotent_with_the_same_key()
    {
        var cashier = await CreateCashierClientAsync();
        var key = Guid.NewGuid().ToString();

        var first = await TryOpenAsync(cashier.Client, cashier.RegisterId, idempotencyKey: key);
        var replay = await TryOpenAsync(cashier.Client, cashier.RegisterId, idempotencyKey: key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(IdOf(await ReadAsync(first)), IdOf(await ReadAsync(replay)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM cash.cash_sessions")));
    }

    // ----- the gateway Sales passes through ----------------------------------------------------------------------------------

    [Fact]
    public async Task Sales_find_the_open_session_of_a_register_through_the_gateway()
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);

        var found = await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetOpenSessionForRegisterAsync(cashier.RegisterId));
        var byId = await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetSessionAsync(IdOf(session)));

        Assert.NotNull(found);
        Assert.Equal(IdOf(session), found.Id);
        Assert.Equal(cashier.User.Id, found.OpenedBy);
        Assert.Equal(CashSessionState.Open, found.Status);
        Assert.False(found.AllowShared);
        Assert.Equal(cashier.RegisterId, byId!.RegisterId);
        Assert.Null((await WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().GetOpenSessionForRegisterAsync(Guid.CreateVersion7()))));
    }

    [Fact]
    public async Task The_opener_can_sell_and_an_unknown_session_is_NO_OPEN_CASH_SESSION()
    {
        var cashier = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));

        Assert.True((await EnsureCanSellAsync(id, cashier.User.Id)).IsSuccess);
        Assert.Equal("NO_OPEN_CASH_SESSION", (await EnsureCanSellAsync(Guid.CreateVersion7(), cashier.User.Id)).Error.Code);
    }

    [Fact]
    public async Task Another_cashier_cannot_sell_in_a_session_that_is_not_shared()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        var result = await EnsureCanSellAsync(id, other.User.Id, canUseShared: true);

        Assert.True(result.IsFailure);
        Assert.Equal("FORBIDDEN", result.Error.Code);
    }

    [Fact]
    public async Task A_shared_session_accepts_cashiers_that_hold_the_shared_use_permission()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{owner.RegisterId}/cash-settings", new { allow_shared_session = true })).StatusCode);
        var session = await OpenAsync(owner.Client, owner.RegisterId);
        var id = IdOf(session);

        Assert.True(session["allow_shared"]!.GetValue<bool>());
        Assert.True((await EnsureCanSellAsync(id, other.User.Id, canUseShared: true)).IsSuccess);
        Assert.Equal("FORBIDDEN", (await EnsureCanSellAsync(id, other.User.Id, canUseShared: false)).Error.Code);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(other.Client, $"/api/v1/cash-sessions/{id}")).StatusCode);
    }

    [Fact]
    public async Task The_shared_setting_is_a_snapshot_of_the_moment_the_session_opened()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));

        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{owner.RegisterId}/cash-settings", new { allow_shared_session = true })).StatusCode);

        Assert.True((await EnsureCanSellAsync(id, other.User.Id, canUseShared: true)).IsFailure);
    }

    // ----- releasing a session without closing it ----------------------------------------------------------------------------

    private Task<HttpResponseMessage> ReleaseAsync(HttpClient client, Guid registerId, string? overrideToken = null) =>
        PostAsync(client, $"/api/v1/registers/{registerId}/current-session/release", overrideToken: overrideToken);

    [Fact]
    public async Task An_admin_releases_the_session_and_another_cashier_takes_it_and_sells()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(other.Client, $"/api/v1/registers/{owner.RegisterId}/current-session")).StatusCode);

        var released = await OkAsync(await ReleaseAsync(admin, owner.RegisterId));

        Assert.Equal("OPEN", released["status"]!.GetValue<string>());
        Assert.Null(released["holder_id"]);
        Assert.Equal(owner.User.Id, released["opened_by"]!.GetValue<Guid>());
        Assert.Equal(1, await AuditCountAsync("cash.session.released"));
        Assert.Equal("FORBIDDEN", (await EnsureCanSellAsync(id, owner.User.Id)).Error.Code);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(other.Client, $"/api/v1/registers/{owner.RegisterId}/current-session")).StatusCode);

        var claimed = await OkAsync(await PostAsync(other.Client, $"/api/v1/cash-sessions/{id}/claim"));

        Assert.Equal(other.User.Id, claimed["holder_id"]!.GetValue<Guid>());
        Assert.Equal($"Test cajero {other.User.Username}", claimed["holder_name"]!.GetValue<string>());
        Assert.True((await EnsureCanSellAsync(id, other.User.Id)).IsSuccess);
        Assert.Equal("FORBIDDEN", (await EnsureCanSellAsync(id, owner.User.Id)).Error.Code);
        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_RELEASED"), await FailureAsync(await PostAsync(owner.Client, $"/api/v1/cash-sessions/{id}/claim")));
        Assert.Equal(1, await AuditCountAsync("cash.session.claimed"));
    }

    [Fact]
    public async Task A_cashier_or_a_supervisor_cannot_release_a_session_without_the_permission_of_an_admin()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();
        var adminWithPin = await CreateUserAsync("admin");
        await OpenAsync(owner.Client, owner.RegisterId);

        Assert.Equal(HttpStatusCode.Forbidden, (await ReleaseAsync(other.Client, owner.RegisterId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReleaseAsync(supervisor, owner.RegisterId)).StatusCode);

        var token = await RequestOverrideAsync(other.Client, adminWithPin.Username, adminWithPin.Pin!, PermissionCodes.CashSessionRelease);
        var released = await OkAsync(await ReleaseAsync(other.Client, owner.RegisterId, token));

        Assert.Null(released["holder_id"]);
        Assert.Equal((HttpStatusCode.Conflict, "SESSION_ALREADY_RELEASED"), await FailureAsync(await ReleaseAsync(await CreateAdminClientAsync(), owner.RegisterId)));
    }

    [Fact]
    public async Task A_closing_session_or_a_register_without_one_cannot_be_released()
    {
        var owner = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await ReleaseAsync(admin, owner.RegisterId)).StatusCode);

        var id = IdOf(await OpenAsync(owner.Client, owner.RegisterId));
        await StartClosingAsync(owner.Client, id);

        Assert.Equal((HttpStatusCode.Conflict, "SESSION_NOT_OPEN"), await FailureAsync(await ReleaseAsync(admin, owner.RegisterId)));
    }
}
