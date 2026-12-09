// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OFF-04: reports over several branches, the sync status of the branches and the incomplete-data marker.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReportingConsolidationTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private sealed record TwoBranches(SetupInfo Setup, Guid Sur, Guid SurRegister, string SurToken, Guid SurTerminal, HttpClient Admin, DateOnly Today);

    private async Task<TwoBranches> TwoBranchesAsync()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var sur = await OkAsync(await PostAsync(admin, "/api/v1/branches", new { code = "SUR", name = "Sucursal Sur", timezone = "America/Bogota" }), HttpStatusCode.Created);
        var register = await OkAsync(await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(sur), code = "S1", name = "Caja Sur", ticket_prefix = "S-" }), HttpStatusCode.Created);
        var (terminalId, token) = await PairTerminalAsync(admin, IdOf(register), "Tablet Sur");
        return new TwoBranches(setup, IdOf(sur), IdOf(register), token, terminalId, admin, await TodayAsync());
    }

    private async Task SalesAsync(TwoBranches rig, decimal mainNet, decimal surNet)
    {
        var now = DateTimeOffset.UtcNow;
        await PublishAsync(CompletedEvent(rig.Setup.BranchId, rig.Setup.RegisterId, Guid.NewGuid(), now, mainNet), rig.Setup.BranchId);
        await PublishAsync(CompletedEvent(rig.Sur, rig.SurRegister, Guid.NewGuid(), now, surNet), rig.Sur);
        await ProcessOutboxAsync();
    }

    private async Task HeartbeatAsync(string token, int? pending = null, DateTimeOffset? oldest = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat") { Content = JsonContent.Create(new { pending_operations = pending, oldest_pending_at = oldest }, options: Json) };
        request.Headers.Add("X-Device-Token", token);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(request)).StatusCode);
    }

    private static string Range(DateOnly day) => $"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";

    // ----- branch filter (RN-1) ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SalesReport_WithRepeatedBranchId_AllOrNothing_ConsolidatesTheBranchesAndSplitsThemByTheBranchDimension()
    {
        var rig = await TwoBranchesAsync();
        await SalesAsync(rig, 1000m, 2500m);
        var range = Range(rig.Today);

        var none = await ReportAsync(rig.Admin, $"sales?{range}&metrics=net");
        var all = await ReportAsync(rig.Admin, $"sales?{range}&metrics=net&branch_id=ALL");
        var both = await ReportAsync(rig.Admin, $"sales?{range}&metrics=net&branch_id={rig.Setup.BranchId}&branch_id={rig.Sur}");
        var one = await ReportAsync(rig.Admin, $"sales?{range}&metrics=net&branch_id={rig.Sur}");
        var split = await ReportAsync(rig.Admin, $"sales?{range}&metrics=net&group_by=branch&branch_id=all");

        Assert.Equal("3500.0000", none["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("3500.0000", all["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("3500.0000", both["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("2500.0000", one["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("1000.0000", Row(split, "branch", rig.Setup.BranchId.ToString())["net"]!.GetValue<string>());
        Assert.Equal("2500.0000", Row(split, "branch", rig.Sur.ToString())["net"]!.GetValue<string>());
    }

    [Fact]
    public async Task EveryReport_AcceptsTheRepeatedBranchId_AndAnythingElseThanAUuidIsRejected()
    {
        var rig = await TwoBranchesAsync();
        await SalesAsync(rig, 1000m, 2500m);
        var branches = $"branch_id={rig.Setup.BranchId}&branch_id={rig.Sur}";

        foreach (var url in new[] { $"sales?{Range(rig.Today)}&{branches}", $"payments?{Range(rig.Today)}&{branches}", $"margin?{Range(rig.Today)}&{branches}", $"inventory-valuation?{branches}" })
        {
            var report = await ReportAsync(rig.Admin, url);
            Assert.NotNull(report["incomplete"]);
        }

        var dashboard = await OkAsync(await GetAsync(rig.Admin, $"/api/v1/dashboard?{branches}"));
        Assert.NotNull(dashboard["incomplete"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(rig.Admin, "/api/v1/reports/sales?branch_id=sur")).StatusCode);
    }

    [Fact]
    public async Task ABranchOutsideTheScopeIs403_AndAbsentOrAllMeansTheBranchesOfTheCaller()
    {
        var rig = await TwoBranchesAsync();
        await SalesAsync(rig, 1000m, 2500m);
        var scoped = CreateBranchClient(rig.Sur, PermissionCodes.ReportsSalesRead);
        var range = Range(rig.Today);

        var outside = await FailureAsync(await GetAsync(scoped, $"/api/v1/reports/sales?{range}&branch_id={rig.Sur}&branch_id={rig.Setup.BranchId}"));
        var alone = await FailureAsync(await GetAsync(scoped, $"/api/v1/reports/sales?{range}&branch_id={rig.Setup.BranchId}"));
        var nothing = await ReportAsync(scoped, $"sales?{range}&metrics=net");
        var all = await ReportAsync(scoped, $"sales?{range}&metrics=net&branch_id=all");

        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), outside);
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), alone);
        Assert.Equal("2500.0000", nothing["totals"]!["net"]!.GetValue<string>());
        Assert.Equal("2500.0000", all["totals"]!["net"]!.GetValue<string>());
    }

    // ----- sync status (RN-3) ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SyncStatus_ReportsEachBranchWithTheOldestLastSeenTheSumAndTheOldestPending()
    {
        var rig = await TwoBranchesAsync();
        var oldest = DateTimeOffset.UtcNow.AddHours(-6);
        await HeartbeatAsync(rig.Setup.DeviceToken, 3, DateTimeOffset.UtcNow.AddHours(-2));
        var second = await PairTerminalAsync(rig.Admin, rig.Setup.RegisterId, "Segunda");
        await HeartbeatAsync(second.DeviceToken, 4, oldest);
        await HeartbeatAsync(rig.SurToken, 0);
        await ExecuteSqlAsync("UPDATE organization.terminals SET last_seen_at = now() - interval '3 hours' WHERE id = @id", ("id", second.TerminalId));
        var revoked = await PairTerminalAsync(rig.Admin, rig.Setup.RegisterId, "Revocada");
        await HeartbeatAsync(revoked.DeviceToken, 50, DateTimeOffset.UtcNow.AddDays(-9));
        await ExecuteSqlAsync("UPDATE organization.terminals SET status = 'REVOKED' WHERE id = @id", ("id", revoked.TerminalId));

        var status = await OkAsync(await GetAsync(rig.Admin, "/api/v1/branches/sync-status"));

        var main = status["data"]!.AsArray().Single(item => item!["branch_id"]!.GetValue<Guid>() == rig.Setup.BranchId)!;
        var sur = status["data"]!.AsArray().Single(item => item!["branch_id"]!.GetValue<Guid>() == rig.Sur)!;
        Assert.Equal(7, main["pending_operations"]!.GetValue<int>());
        Assert.InRange(Math.Abs((main["oldest_pending_at"]!.GetValue<DateTimeOffset>() - oldest).TotalSeconds), 0, 1);
        Assert.InRange((DateTimeOffset.UtcNow - main["last_sync_at"]!.GetValue<DateTimeOffset>()).TotalHours, 2.9, 3.1);
        Assert.Equal(2, main["terminals"]!.AsArray().Count);
        Assert.Equal(0, sur["pending_operations"]!.GetValue<int>());
        Assert.Null(sur["oldest_pending_at"]);
        Assert.InRange((DateTimeOffset.UtcNow - sur["last_sync_at"]!.GetValue<DateTimeOffset>()).TotalMinutes, 0, 2);
        Assert.Single(sur["terminals"]!.AsArray());
        Assert.Equal(rig.SurTerminal, sur["terminals"]![0]!["terminal_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task SyncStatus_OnlyShowsTheBranchesOfTheScope_AndNeedsTheSalesReportPermission()
    {
        var rig = await TwoBranchesAsync();
        var scoped = CreateBranchClient(rig.Sur, PermissionCodes.ReportsSalesRead);

        var status = await OkAsync(await GetAsync(scoped, "/api/v1/branches/sync-status"));

        Assert.Equal(rig.Sur, Assert.Single(status["data"]!.AsArray())!["branch_id"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(CreateBranchClient(rig.Sur, PermissionCodes.ReportsInventoryRead), "/api/v1/branches/sync-status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(NewClient(), "/api/v1/branches/sync-status")).StatusCode);
    }

    // ----- incomplete data (RN-4) ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Incomplete_IsAlwaysThere_ListsThePendingTerminalsWhoseQueueCanReachThePeriod_AndIsEmptyOtherwise()
    {
        var rig = await TwoBranchesAsync();
        var oldest = DateTimeOffset.UtcNow.AddDays(-3);
        await SalesAsync(rig, 1000m, 2500m);
        var clean = await ReportAsync(rig.Admin, $"sales?{Range(rig.Today)}");

        await HeartbeatAsync(rig.SurToken, 5, oldest);
        var today = await ReportAsync(rig.Admin, $"sales?{Range(rig.Today)}");
        var beforeThePendingOnes = await ReportAsync(rig.Admin, $"sales?from={rig.Today.AddDays(-20):yyyy-MM-dd}&to={rig.Today.AddDays(-5):yyyy-MM-dd}");
        var onlyMain = await ReportAsync(rig.Admin, $"sales?{Range(rig.Today)}&branch_id={rig.Setup.BranchId}");
        var longer = await ReportAsync(rig.Admin, $"sales?from={rig.Today.AddDays(-20):yyyy-MM-dd}&to={rig.Today:yyyy-MM-dd}");

        Assert.Empty(clean["incomplete"]!.AsArray());
        var item = Assert.Single(today["incomplete"]!.AsArray())!;
        Assert.Equal(rig.Sur, item["branch_id"]!.GetValue<Guid>());
        Assert.Equal(rig.SurTerminal, item["terminal_id"]!.GetValue<Guid>());
        Assert.Equal(5, item["pending_operations"]!.GetValue<int>());
        Assert.InRange(Math.Abs((item["oldest_pending_at"]!.GetValue<DateTimeOffset>() - oldest).TotalSeconds), 0, 1);
        Assert.Empty(beforeThePendingOnes["incomplete"]!.AsArray());
        Assert.Empty(onlyMain["incomplete"]!.AsArray());
        Assert.Single(longer["incomplete"]!.AsArray());

        await HeartbeatAsync(rig.SurToken, 0);
        Assert.Empty((await ReportAsync(rig.Admin, $"sales?{Range(rig.Today)}"))["incomplete"]!.AsArray());
    }

    [Fact]
    public async Task Incomplete_AlsoMarksThePaymentsMarginAndInventoryReportsAndTheDashboard_ButNotARevokedTerminal()
    {
        var rig = await TwoBranchesAsync();
        await HeartbeatAsync(rig.SurToken, 2, DateTimeOffset.UtcNow.AddHours(-5));

        foreach (var path in new[] { $"payments?{Range(rig.Today)}", $"margin?{Range(rig.Today)}", "inventory-valuation" })
        {
            Assert.Single((await ReportAsync(rig.Admin, path))["incomplete"]!.AsArray());
        }

        Assert.Single((await OkAsync(await GetAsync(rig.Admin, "/api/v1/dashboard")))["incomplete"]!.AsArray());

        await ExecuteSqlAsync("UPDATE organization.terminals SET status = 'REVOKED' WHERE id = @id", ("id", rig.SurTerminal));
        Assert.Empty((await ReportAsync(rig.Admin, $"payments?{Range(rig.Today)}"))["incomplete"]!.AsArray());
    }

    [Fact]
    public async Task Exports_CarryTheIncompleteNoteInTheCsv_AndAnExportOfACompleteReportHasNone()
    {
        var rig = await TwoBranchesAsync();
        await SalesAsync(rig, 1000m, 2500m);
        var url = $"/api/v1/reports/sales?{Range(rig.Today)}&group_by=branch&metrics=net&format=csv";

        var complete = Encoding.UTF8.GetString(await (await GetAsync(rig.Admin, url)).Content.ReadAsByteArrayAsync());
        await HeartbeatAsync(rig.SurToken, 4, DateTimeOffset.UtcNow.AddDays(-1));
        var incomplete = Encoding.UTF8.GetString(await (await GetAsync(rig.Admin, url + $"&branch_id={rig.Sur}&branch_id={rig.Setup.BranchId}")).Content.ReadAsByteArrayAsync());

        Assert.DoesNotContain("sin sincronizar", complete);
        Assert.Contains("sin sincronizar", incomplete);
        Assert.Contains(rig.SurTerminal.ToString(), incomplete);
        Assert.Contains("4 pendientes", incomplete);
        Assert.Equal("%PDF", Encoding.ASCII.GetString((await (await GetAsync(rig.Admin, url.Replace("format=csv", "format=pdf"))).Content.ReadAsByteArrayAsync())[..4]));
    }
}
