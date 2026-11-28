// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAJ-03: cash differences by session and by cashier, visibility, date cuts, limits and the CSV/PDF export.</summary>
public sealed class CashReportTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    private sealed record Scenario(CashierSession A, CashierSession B, HttpClient Supervisor, TestUser SupervisorUser, HttpClient Admin, Guid[] SessionsOfA, Guid[] SessionsOfB);

    private static string Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Bogota"))).ToString("yyyy-MM-dd");

    /// <summary>Opens a session for <paramref name="cashier"/> and closes it with the given difference (a supervisor authorizes the ones beyond 2,000).</summary>
    private async Task<Guid> ClosedWithDifferenceAsync(CashierSession cashier, decimal difference, HttpClient supervisor)
    {
        var id = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, note: "Turno"));
        var counted = 100000m + difference;
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(cashier.Client, id)).StatusCode);
        await OkAsync(await DeclareAsync(cashier.Client, id, Money(counted), floatLeft: Money(counted)));
        var closer = Math.Abs(difference) > 2000m ? supervisor : cashier.Client;
        await OkAsync(await CloseAsync(closer, id, note: Math.Abs(difference) > 2000m ? "Faltante revisado" : null));
        return id;
    }

    /// <summary>Four shortages and one surplus: cashier A closes -1000, -3000 (authorized) and -500; cashier B closes -2500 (authorized) and +1500.</summary>
    private async Task<Scenario> ScenarioAsync()
    {
        var a = await CreateCashierClientAsync();
        var b = await CreateCashierClientAsync();
        var (supervisor, supervisorUser) = await CreateSupervisorClientAsync();
        var admin = await CreateAdminClientAsync();
        var sessionsA = new List<Guid>();
        var sessionsB = new List<Guid>();
        foreach (var difference in new[] { -1000m, -3000m, -500m })
        {
            sessionsA.Add(await ClosedWithDifferenceAsync(a, difference, supervisor));
        }

        foreach (var difference in new[] { -2500m, 1500m })
        {
            sessionsB.Add(await ClosedWithDifferenceAsync(b, difference, supervisor));
        }

        return new Scenario(a, b, supervisor, supervisorUser, admin, [.. sessionsA], [.. sessionsB]);
    }

    private static JsonNode Row(JsonNode report, Guid sessionId) => report["data"]!.AsArray().Single(node => node!["session_id"]!.GetValue<Guid>() == sessionId)!;

    [Fact]
    public async Task The_report_lists_the_closed_sessions_with_their_differences()
    {
        var s = await ScenarioAsync();
        var open = await OpenAsync(s.A.Client, s.A.RegisterId, note: "Turno");

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");

        Assert.Equal("COP", report["currency"]!.GetValue<string>());
        Assert.Equal(5, report["data"]!.AsArray().Count);
        Assert.False(report["data"]!.AsArray().Any(node => node!["session_id"]!.GetValue<Guid>() == IdOf(open)), "open sessions are not part of the report");
        var second = Row(report, s.SessionsOfA[1]);
        Assert.Equal(-3000m, Dec(second["cash_difference"]));
        Assert.Equal(100000m, Dec(second["expected_cash"]));
        Assert.Equal(97000m, Dec(second["counted_cash"]));
        Assert.True(second["out_of_tolerance"]!.GetValue<bool>());
        Assert.Contains("supervisor", second["approved_by_name"]!.GetValue<string>());
        Assert.Equal(s.A.User.Id, second["opened_by"]!.GetValue<Guid>());
        Assert.Equal("Caja 1", second["register_name"]!.GetValue<string>());
        Assert.False(Row(report, s.SessionsOfA[0])["out_of_tolerance"]!.GetValue<bool>());

        var summary = report["summary"]!;
        Assert.Equal(5, summary["sessions"]!.GetValue<int>());
        Assert.Equal(1500m, Dec(summary["surplus_total"]));
        Assert.Equal(-7000m, Dec(summary["shortage_total"]));
        Assert.Equal(-5500m, Dec(summary["net"]));
        Assert.Equal(2, summary["out_of_tolerance_sessions"]!.GetValue<int>());
    }

    [Fact]
    public async Task The_report_by_cashier_adds_up_sessions_surpluses_shortages_and_sessions_out_of_tolerance()
    {
        var s = await ScenarioAsync();
        SalesStub.Summaries[s.SessionsOfA[0]] = SalesSessionSummary.Empty with { VoidsCount = 2 };
        SalesStub.Summaries[s.SessionsOfA[1]] = SalesSessionSummary.Empty with { VoidsCount = 1 };

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}");

        var rows = report["data"]!.AsArray();
        Assert.Equal(2, rows.Count);
        var a = rows.Single(node => node!["user_id"]!.GetValue<Guid>() == s.A.User.Id)!;
        Assert.Equal(3, a["sessions"]!.GetValue<int>());
        Assert.Equal(0m, Dec(a["surplus_total"]));
        Assert.Equal(-4500m, Dec(a["shortage_total"]));
        Assert.Equal(-4500m, Dec(a["net"]));
        Assert.Equal(1, a["out_of_tolerance_sessions"]!.GetValue<int>());
        Assert.Equal(3, a["authorized_voids"]!.GetValue<int>());
        Assert.Contains("cajero", a["name"]!.GetValue<string>());
        var b = rows.Single(node => node!["user_id"]!.GetValue<Guid>() == s.B.User.Id)!;
        Assert.Equal(2, b["sessions"]!.GetValue<int>());
        Assert.Equal(1500m, Dec(b["surplus_total"]));
        Assert.Equal(-2500m, Dec(b["shortage_total"]));
        Assert.Equal(-1000m, Dec(b["net"]));
        Assert.Equal(1, b["out_of_tolerance_sessions"]!.GetValue<int>());
        Assert.Equal(0, b["authorized_voids"]!.GetValue<int>());
        Assert.True(s.A.User.Id == (rows[0]!["user_id"]!.GetValue<Guid>()), "the worst net comes first");
    }

    [Fact]
    public async Task A_shared_session_lists_the_cashiers_that_sold_and_how_much()
    {
        var s = await ScenarioAsync();
        SalesStub.Summaries[s.SessionsOfA[0]] = SalesSessionSummary.Empty with { SoldByCashier = [new CashierSales(s.A.User.Id, 4, 80000m), new CashierSales(s.B.User.Id, 2, 20000m)] };

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");

        var sold = Row(report, s.SessionsOfA[0])["sold_by_cashier"]!.AsArray();
        Assert.Equal(2, sold.Count);
        Assert.Equal(s.B.User.Id, sold[1]!["cashier_id"]!.GetValue<Guid>());
        Assert.Contains("cajero", sold[1]!["name"]!.GetValue<string>());
        Assert.Equal(20000m, Dec(sold[1]!["amount"]));
        Assert.Empty(Row(report, s.SessionsOfA[1])["sold_by_cashier"]!.AsArray());
    }

    // ----- visibility ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_cashier_sees_only_the_sessions_they_opened()
    {
        var s = await ScenarioAsync();

        var own = await GetOkAsync(s.A.Client, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");
        var byCashier = await GetOkAsync(s.B.Client, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}");

        Assert.Equal(3, own["data"]!.AsArray().Count);
        Assert.True((own["data"]!.AsArray()).All(node => node!["opened_by"]!.GetValue<Guid>() == s.A.User.Id));
        Assert.Single(byCashier["data"]!.AsArray());
        Assert.Equal(s.B.User.Id, byCashier["data"]![0]!["user_id"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(s.A.Client, $"/api/v1/reports/cash-differences?user_id={s.B.User.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(s.A.Client, $"/api/v1/reports/cash-differences?user_id={s.A.User.Id}&from={Today()}&to={Today()}")).StatusCode);
    }

    [Fact]
    public async Task The_sessions_of_everybody_need_the_cash_report_permission()
    {
        var s = await ScenarioAsync();

        foreach (var client in new[] { s.Admin, s.Supervisor })
        {
            var all = await GetOkAsync(client, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");
            Assert.Equal(5, all["data"]!.AsArray().Count);
        }

        var nobody = CreateAuthenticatedClient("catalog.read");
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(nobody, "/api/v1/reports/cash-differences")).StatusCode);
        var readCash = CreateAuthenticatedClient("reports.cash.read");
        Assert.Equal(5, (await GetOkAsync(readCash, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}"))["data"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(Client, "/api/v1/reports/cash-differences")).StatusCode);
    }

    // ----- filters and date cuts ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_out_of_tolerance_register_branch_and_user_filters_narrow_the_report()
    {
        var s = await ScenarioAsync();
        var setup = await CompleteSetupAsync();
        var window = $"from={Today()}&to={Today()}";

        var outOfTolerance = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&only_out_of_tolerance=true");
        Assert.Equivalent(new[] { s.SessionsOfA[1], s.SessionsOfB[0] }, outOfTolerance["data"]!.AsArray().Select(node => node!["session_id"]!.GetValue<Guid>()));

        Assert.Equal(5, (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&register_id={setup.RegisterId}"))["data"]!.AsArray().Count);
        Assert.Empty((await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&register_id={Guid.CreateVersion7()}"))["data"]!.AsArray());
        Assert.Equal(5, (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&branch_id={setup.BranchId}"))["data"]!.AsArray().Count);
        Assert.Empty((await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&branch_id={Guid.CreateVersion7()}"))["data"]!.AsArray());
        Assert.Equal(2, (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&user_id={s.B.User.Id}"))["data"]!.AsArray().Count);
        Assert.Equal(2, (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?{window}&only_out_of_tolerance=true"))["data"]!.AsArray().Count);
    }

    [Fact]
    public async Task Date_cuts_use_the_business_time_zone_over_the_opening_instant()
    {
        var s = await ScenarioAsync();
        // Bogota is UTC-5: 2026-06-16 04:59:59Z is 23:59:59 of June 15 there, 05:00:00Z is already June 16.
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET opened_at = '2026-06-16 04:59:59+00' WHERE id = @id", ("id", s.SessionsOfA[0]));
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET opened_at = '2026-06-16 05:00:00+00' WHERE id = @id", ("id", s.SessionsOfA[1]));
        await ExecuteSqlAsync("UPDATE cash.cash_sessions SET opened_at = '2026-06-15 05:00:00+00' WHERE id = @id", ("id", s.SessionsOfA[2]));

        async Task<Guid[]> Ids(string from, string to) =>
            [.. (await GetOkAsync(s.A.Client, $"/api/v1/reports/cash-differences?from={from}&to={to}"))["data"]!.AsArray().Select(node => node!["session_id"]!.GetValue<Guid>())];

        Assert.Equivalent(new[] { s.SessionsOfA[2], s.SessionsOfA[0] }, (await Ids("2026-06-15", "2026-06-15")));
        Assert.Equal(new[] { s.SessionsOfA[1] }, (await Ids("2026-06-16", "2026-06-16")));
        Assert.Empty((await Ids("2026-06-14", "2026-06-14")));
        Assert.Equal(3, (await Ids("2026-06-15", "2026-06-16")).Length);
    }

    [Fact]
    public async Task The_range_cannot_exceed_366_days()
    {
        var s = await ScenarioAsync();

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DATE_RANGE_TOO_LARGE"), (await FailureAsync(await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2025-01-01&to=2026-11-26"))));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DATE_RANGE_TOO_LARGE"), (await FailureAsync(await GetAsync(s.Admin, "/api/v1/reports/cash-differences/by-cashier?from=2025-11-25&to=2026-11-26"))));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2025-11-26&to=2026-11-26")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2026-11-26&to=2026-11-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?format=xml")).StatusCode);
    }

    [Fact]
    public async Task Without_dates_the_report_covers_the_last_30_days()
    {
        var s = await ScenarioAsync();

        var report = await GetOkAsync(s.Admin, "/api/v1/reports/cash-differences");

        Assert.Equal(5, report["data"]!.AsArray().Count);
        Assert.Equal(Today(), report["to"]!.GetValue<string>());
    }

    // ----- export -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_csv_export_has_a_bom_dot_decimals_and_the_currency_in_the_money_headers()
    {
        var s = await ScenarioAsync();

        var response = await GetAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains(".csv", response.Content.Headers.ContentDisposition!.FileName!);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Sesión,Caja,Sucursal,Cajero,Apertura (UTC),Cierre (UTC),Esperado (COP),Contado (COP),Diferencia (COP),Tolerancia (COP),Fuera de tolerancia,Aprobó,Observación", lines[0]);
        Assert.Equal(6, lines.Length);
        var shortage = lines.Single(line => line.Contains("Faltante revisado") && line.Contains(",-3000,"));
        var cells = shortage.Split(',');
        Assert.Equal("100000", cells[6]);
        Assert.Equal("97000", cells[7]);
        Assert.Equal("-3000", cells[8]);
        Assert.Equal("true", cells[10]);
        Assert.True(lines.All(line => !line.Contains("100,000") && !line.Contains("100000.0000")));
    }

    [Fact]
    public async Task The_by_cashier_csv_has_its_own_columns()
    {
        var s = await ScenarioAsync();

        var response = await GetAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}&format=csv");

        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Cajero,Sesiones,Sobrantes (COP),Faltantes (COP),Neto (COP),Sesiones fuera de tolerancia,Anulaciones autorizadas", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.EndsWith(",3,0,-4500,-4500,1,0", lines[1]);
    }

    [Fact]
    public async Task The_pdf_export_has_the_heading_and_the_table()
    {
        var s = await ScenarioAsync();

        foreach (var path in new[] { "cash-differences", "cash-differences/by-cashier" })
        {
            var response = await GetAsync(s.Admin, $"/api/v1/reports/{path}?from={Today()}&to={Today()}&format=pdf");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
            Assert.True(bytes.Length > 1500);
        }
    }

    [Fact]
    public async Task Exporting_needs_the_export_permission_and_every_export_is_audited()
    {
        var s = await ScenarioAsync();
        var readOnly = CreateAuthenticatedClient("reports.cash.read");

        Assert.Equal("FORBIDDEN", (await FailureAsync(await GetAsync(readOnly, "/api/v1/reports/cash-differences?format=csv"))).Code);
        Assert.Equal("FORBIDDEN", (await FailureAsync(await GetAsync(s.A.Client, "/api/v1/reports/cash-differences?format=csv"))).Code);
        Assert.Equal(0, (await AuditCountAsync("report.exported")));

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(s.Supervisor, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}&format=pdf")).StatusCode);

        Assert.Equal(2, (await AuditCountAsync("report.exported")));
        Assert.Contains("cash-differences", (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'report.exported' ORDER BY seq LIMIT 1"))!);
    }

    [Fact]
    public async Task A_cashier_with_an_override_for_the_export_permission_can_export_their_own_sessions()
    {
        var s = await ScenarioAsync();
        var token = await RequestOverrideAsync(s.A.Client, s.SupervisorUser.Username, s.SupervisorUser.Pin!, "reports.export");

        var response = await SendAsync(s.A.Client, HttpMethod.Get, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv", overrideToken: token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        Assert.Equal(4, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'report.exported' AND authorized_by = @s", ("s", s.SupervisorUser.Id))));
    }
}
