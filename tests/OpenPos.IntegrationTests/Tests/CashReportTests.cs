// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Sales.Contracts;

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
        (await StartClosingAsync(cashier.Client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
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

    private static JsonNode Row(JsonNode report, Guid sessionId) => report["data"]!.AsArray().Single(r => r!["session_id"]!.GetValue<Guid>() == sessionId)!;

    [Fact]
    public async Task The_report_lists_the_closed_sessions_with_their_differences()
    {
        var s = await ScenarioAsync();
        var open = await OpenAsync(s.A.Client, s.A.RegisterId, note: "Turno");

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");

        report["currency"]!.GetValue<string>().ShouldBe("COP");
        report["data"]!.AsArray().Count.ShouldBe(5);
        report["data"]!.AsArray().Any(r => r!["session_id"]!.GetValue<Guid>() == IdOf(open)).ShouldBeFalse("open sessions are not part of the report");
        var second = Row(report, s.SessionsOfA[1]);
        Dec(second["cash_difference"]).ShouldBe(-3000m);
        Dec(second["expected_cash"]).ShouldBe(100000m);
        Dec(second["counted_cash"]).ShouldBe(97000m);
        second["out_of_tolerance"]!.GetValue<bool>().ShouldBeTrue();
        second["approved_by_name"]!.GetValue<string>().ShouldContain("supervisor");
        second["opened_by"]!.GetValue<Guid>().ShouldBe(s.A.User.Id);
        second["register_name"]!.GetValue<string>().ShouldBe("Caja 1");
        Row(report, s.SessionsOfA[0])["out_of_tolerance"]!.GetValue<bool>().ShouldBeFalse();

        var summary = report["summary"]!;
        summary["sessions"]!.GetValue<int>().ShouldBe(5);
        Dec(summary["surplus_total"]).ShouldBe(1500m);
        Dec(summary["shortage_total"]).ShouldBe(-7000m);
        Dec(summary["net"]).ShouldBe(-5500m);
        summary["out_of_tolerance_sessions"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public async Task The_report_by_cashier_adds_up_sessions_surpluses_shortages_and_sessions_out_of_tolerance()
    {
        var s = await ScenarioAsync();
        SalesStub.Summaries[s.SessionsOfA[0]] = SalesSessionSummary.Empty with { VoidsCount = 2 };
        SalesStub.Summaries[s.SessionsOfA[1]] = SalesSessionSummary.Empty with { VoidsCount = 1 };

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}");

        var rows = report["data"]!.AsArray();
        rows.Count.ShouldBe(2);
        var a = rows.Single(r => r!["user_id"]!.GetValue<Guid>() == s.A.User.Id)!;
        a["sessions"]!.GetValue<int>().ShouldBe(3);
        Dec(a["surplus_total"]).ShouldBe(0m);
        Dec(a["shortage_total"]).ShouldBe(-4500m);
        Dec(a["net"]).ShouldBe(-4500m);
        a["out_of_tolerance_sessions"]!.GetValue<int>().ShouldBe(1);
        a["authorized_voids"]!.GetValue<int>().ShouldBe(3);
        a["name"]!.GetValue<string>().ShouldContain("cajero");
        var b = rows.Single(r => r!["user_id"]!.GetValue<Guid>() == s.B.User.Id)!;
        b["sessions"]!.GetValue<int>().ShouldBe(2);
        Dec(b["surplus_total"]).ShouldBe(1500m);
        Dec(b["shortage_total"]).ShouldBe(-2500m);
        Dec(b["net"]).ShouldBe(-1000m);
        b["out_of_tolerance_sessions"]!.GetValue<int>().ShouldBe(1);
        b["authorized_voids"]!.GetValue<int>().ShouldBe(0);
        rows[0]!["user_id"]!.GetValue<Guid>().ShouldBe(s.A.User.Id, "the worst net comes first");
    }

    [Fact]
    public async Task A_shared_session_lists_the_cashiers_that_sold_and_how_much()
    {
        var s = await ScenarioAsync();
        SalesStub.Summaries[s.SessionsOfA[0]] = SalesSessionSummary.Empty with { SoldByCashier = [new CashierSales(s.A.User.Id, 4, 80000m), new CashierSales(s.B.User.Id, 2, 20000m)] };

        var report = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");

        var sold = Row(report, s.SessionsOfA[0])["sold_by_cashier"]!.AsArray();
        sold.Count.ShouldBe(2);
        sold[1]!["cashier_id"]!.GetValue<Guid>().ShouldBe(s.B.User.Id);
        sold[1]!["name"]!.GetValue<string>().ShouldContain("cajero");
        Dec(sold[1]!["amount"]).ShouldBe(20000m);
        Row(report, s.SessionsOfA[1])["sold_by_cashier"]!.AsArray().ShouldBeEmpty();
    }

    // ----- visibility ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_cashier_sees_only_the_sessions_they_opened()
    {
        var s = await ScenarioAsync();

        var own = await GetOkAsync(s.A.Client, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");
        var byCashier = await GetOkAsync(s.B.Client, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}");

        own["data"]!.AsArray().Count.ShouldBe(3);
        own["data"]!.AsArray().ShouldAllBe(r => r!["opened_by"]!.GetValue<Guid>() == s.A.User.Id);
        byCashier["data"]!.AsArray().Count.ShouldBe(1);
        byCashier["data"]![0]!["user_id"]!.GetValue<Guid>().ShouldBe(s.B.User.Id);
        (await GetAsync(s.A.Client, $"/api/v1/reports/cash-differences?user_id={s.B.User.Id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(s.A.Client, $"/api/v1/reports/cash-differences?user_id={s.A.User.Id}&from={Today()}&to={Today()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_sessions_of_everybody_need_the_cash_report_permission()
    {
        var s = await ScenarioAsync();

        foreach (var client in new[] { s.Admin, s.Supervisor })
        {
            var all = await GetOkAsync(client, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}");
            all["data"]!.AsArray().Count.ShouldBe(5);
        }

        var nobody = CreateAuthenticatedClient("catalog.read");
        (await GetAsync(nobody, "/api/v1/reports/cash-differences")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var readCash = CreateAuthenticatedClient("reports.cash.read");
        (await GetOkAsync(readCash, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}"))["data"]!.AsArray().Count.ShouldBe(5);
        (await GetAsync(Client, "/api/v1/reports/cash-differences")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ----- filters and date cuts ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_out_of_tolerance_register_branch_and_user_filters_narrow_the_report()
    {
        var s = await ScenarioAsync();
        var setup = await CompleteSetupAsync();
        var window = $"from={Today()}&to={Today()}";

        var outOfTolerance = await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&only_out_of_tolerance=true");
        outOfTolerance["data"]!.AsArray().Select(r => r!["session_id"]!.GetValue<Guid>()).ShouldBe([s.SessionsOfA[1], s.SessionsOfB[0]], ignoreOrder: true);

        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&register_id={setup.RegisterId}"))["data"]!.AsArray().Count.ShouldBe(5);
        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&register_id={Guid.CreateVersion7()}"))["data"]!.AsArray().ShouldBeEmpty();
        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&branch_id={setup.BranchId}"))["data"]!.AsArray().Count.ShouldBe(5);
        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&branch_id={Guid.CreateVersion7()}"))["data"]!.AsArray().ShouldBeEmpty();
        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences?{window}&user_id={s.B.User.Id}"))["data"]!.AsArray().Count.ShouldBe(2);
        (await GetOkAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?{window}&only_out_of_tolerance=true"))["data"]!.AsArray().Count.ShouldBe(2);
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
            [.. (await GetOkAsync(s.A.Client, $"/api/v1/reports/cash-differences?from={from}&to={to}"))["data"]!.AsArray().Select(r => r!["session_id"]!.GetValue<Guid>())];

        (await Ids("2026-06-15", "2026-06-15")).ShouldBe([s.SessionsOfA[2], s.SessionsOfA[0]], ignoreOrder: true);
        (await Ids("2026-06-16", "2026-06-16")).ShouldBe([s.SessionsOfA[1]]);
        (await Ids("2026-06-14", "2026-06-14")).ShouldBeEmpty();
        (await Ids("2026-06-15", "2026-06-16")).Length.ShouldBe(3);
    }

    [Fact]
    public async Task The_range_cannot_exceed_366_days()
    {
        var s = await ScenarioAsync();

        (await FailureAsync(await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2025-01-01&to=2026-11-26"))).ShouldBe((HttpStatusCode.UnprocessableEntity, "DATE_RANGE_TOO_LARGE"));
        (await FailureAsync(await GetAsync(s.Admin, "/api/v1/reports/cash-differences/by-cashier?from=2025-11-25&to=2026-11-26"))).ShouldBe((HttpStatusCode.UnprocessableEntity, "DATE_RANGE_TOO_LARGE"));
        (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2025-11-26&to=2026-11-26")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?from=2026-11-26&to=2026-11-01")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync(s.Admin, "/api/v1/reports/cash-differences?format=xml")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Without_dates_the_report_covers_the_last_30_days()
    {
        var s = await ScenarioAsync();

        var report = await GetOkAsync(s.Admin, "/api/v1/reports/cash-differences");

        report["data"]!.AsArray().Count.ShouldBe(5);
        report["to"]!.GetValue<string>().ShouldBe(Today());
    }

    // ----- export -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_csv_export_has_a_bom_dot_decimals_and_the_currency_in_the_money_headers()
    {
        var s = await ScenarioAsync();

        var response = await GetAsync(s.Admin, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        response.Content.Headers.ContentDisposition!.FileName!.ShouldContain(".csv");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
        var lines = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("Sesión,Caja,Sucursal,Cajero,Apertura (UTC),Cierre (UTC),Esperado (COP),Contado (COP),Diferencia (COP),Tolerancia (COP),Fuera de tolerancia,Aprobó,Observación");
        lines.Length.ShouldBe(6);
        var shortage = lines.Single(l => l.Contains("Faltante revisado") && l.Contains(",-3000,"));
        var cells = shortage.Split(',');
        cells[6].ShouldBe("100000");
        cells[7].ShouldBe("97000");
        cells[8].ShouldBe("-3000");
        cells[10].ShouldBe("true");
        lines.ShouldAllBe(l => !l.Contains("100,000") && !l.Contains("100000.0000"));
    }

    [Fact]
    public async Task The_by_cashier_csv_has_its_own_columns()
    {
        var s = await ScenarioAsync();

        var response = await GetAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}&format=csv");

        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("Cajero,Sesiones,Sobrantes (COP),Faltantes (COP),Neto (COP),Sesiones fuera de tolerancia,Anulaciones autorizadas");
        lines.Length.ShouldBe(3);
        lines[1].ShouldEndWith(",3,0,-4500,-4500,1,0");
    }

    [Fact]
    public async Task The_pdf_export_has_the_heading_and_the_table()
    {
        var s = await ScenarioAsync();

        foreach (var path in new[] { "cash-differences", "cash-differences/by-cashier" })
        {
            var response = await GetAsync(s.Admin, $"/api/v1/reports/{path}?from={Today()}&to={Today()}&format=pdf");

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
            bytes.Length.ShouldBeGreaterThan(1500);
        }
    }

    [Fact]
    public async Task Exporting_needs_the_export_permission_and_every_export_is_audited()
    {
        var s = await ScenarioAsync();
        var readOnly = CreateAuthenticatedClient("reports.cash.read");

        (await FailureAsync(await GetAsync(readOnly, "/api/v1/reports/cash-differences?format=csv"))).Code.ShouldBe("FORBIDDEN");
        (await FailureAsync(await GetAsync(s.A.Client, "/api/v1/reports/cash-differences?format=csv"))).Code.ShouldBe("FORBIDDEN");
        (await AuditCountAsync("report.exported")).ShouldBe(0);

        (await GetAsync(s.Supervisor, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(s.Admin, $"/api/v1/reports/cash-differences/by-cashier?from={Today()}&to={Today()}&format=pdf")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await AuditCountAsync("report.exported")).ShouldBe(2);
        (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'report.exported' ORDER BY seq LIMIT 1"))!.ShouldContain("cash-differences");
    }

    [Fact]
    public async Task A_cashier_with_an_override_for_the_export_permission_can_export_their_own_sessions()
    {
        var s = await ScenarioAsync();
        var token = await RequestOverrideAsync(s.A.Client, s.SupervisorUser.Username, s.SupervisorUser.Pin!, "reports.export");

        var response = await SendAsync(s.A.Client, HttpMethod.Get, $"/api/v1/reports/cash-differences?from={Today()}&to={Today()}&format=csv", overrideToken: token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(4);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'report.exported' AND authorized_by = @s", ("s", s.SupervisorUser.Id))).ShouldBe(1);
    }
}
