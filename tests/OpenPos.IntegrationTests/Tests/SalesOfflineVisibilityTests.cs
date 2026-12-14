// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>ADR 0017 §15: a sale pushed by a terminal is visible through the cash session it went into, not through the operator the terminal claims.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesOfflineVisibilityTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    private const string Search = "/api/v1/sales?limit=200";

    private async Task<HttpClient> SignedInAsync(Guid terminalId, string deviceToken, TestUser user)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());
        Assert.NotEqual(Guid.Empty, terminalId);
        return client;
    }

    /// <summary>A cashier with a session of his own on a new register of the branch of <paramref name="rig"/>.</summary>
    private async Task<(HttpClient Client, TestUser User, Guid SessionId)> OtherCashierAsync(Rig rig)
    {
        var admin = await CreateAdminClientAsync();
        var register = await OkAsync(await PostAsync(admin, "/api/v1/registers", new { branch_id = rig.Cashier.BranchId, code = "V" + Guid.NewGuid().ToString("N")[..6], name = "Caja V", ticket_prefix = "V" + Guid.NewGuid().ToString("N")[..4] + "-", next_ticket_number = 1 }), HttpStatusCode.Created);
        var (terminalId, token) = await PairTerminalAsync(admin, IdOf(register));
        var user = await CreateUserAsync("cajero");
        var client = await SignedInAsync(terminalId, token, user);
        var session = await OpenAsync(client, IdOf(register));
        return (client, user, IdOf(session));
    }

    private static HashSet<Guid> Ids(JsonNode page) => [.. page["data"]!.AsArray().Select(row => row!["id"]!.GetValue<Guid>())];

    private async Task<Guid> PushSaleClaimingAsync(Rig rig, Guid claimedCashier, string ticket)
    {
        var saleId = Guid.NewGuid();
        var op = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", SaleDoc(rig, saleId, ticket, [SaleLine(rig.Product, 3500m, 1m)], 3500m, cashierId: claimedCashier));
        Assert.Equal("APPLIED", StatusOf(await PushAsync(rig, op), 0));
        return saleId;
    }

    [Fact]
    public async Task APushedSale_ClaimingAnotherCashier_IsSeenByTheOwnerOfTheSession_AndNotByTheClaimedOne()
    {
        var rig = await NewRigAsync();
        var (other, otherUser, _) = await OtherCashierAsync(rig);
        var saleId = await PushSaleClaimingAsync(rig, otherUser.Id, "OFF-VIS-1");

        Assert.True(await ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Contains(saleId, Ids(await GetOkAsync(rig.Cashier.Client, Search)));
        Assert.DoesNotContain(saleId, Ids(await GetOkAsync(other, Search)));
    }

    [Fact]
    public async Task APushedSale_IsSeenByTheOpenerWithinThePeriodOfTheSession_AndNotOutsideIt()
    {
        var rig = await NewRigAsync();
        var saleId = await PushSaleClaimingAsync(rig, rig.Cashier.User.Id, "OFF-VIS-2");
        var completed = new DateTimeOffset(DateTime.SpecifyKind(await ScalarAsync<DateTime>("SELECT completed_at FROM sales.sales WHERE id = @id", ("id", saleId)), DateTimeKind.Utc));
        string At(DateTimeOffset value) => Uri.EscapeDataString(value.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        Assert.Contains(saleId, Ids(await GetOkAsync(rig.Cashier.Client, $"{Search}&from={At(completed.AddHours(-1))}&to={At(completed.AddHours(1))}")));
        Assert.DoesNotContain(saleId, Ids(await GetOkAsync(rig.Cashier.Client, $"{Search}&from={At(completed.AddDays(-3))}&to={At(completed.AddDays(-2))}")));
    }

    [Fact]
    public async Task ASaleSyncedLate_IsSeenByTheOpener_InAPeriodThatStartsAfterItsSessionClosed()
    {
        var rig = await NewRigAsync();
        var saleId = await PushSaleClaimingAsync(rig, rig.Cashier.User.Id, "OFF-VIS-LATE");
        var completed = new DateTimeOffset(DateTime.SpecifyKind(await ScalarAsync<DateTime>("SELECT completed_at FROM sales.sales WHERE id = @id", ("id", saleId)), DateTimeKind.Utc));
        await ExecuteSqlAsync(
            "UPDATE cash.cash_sessions SET opened_at = @completed - interval '3 days', closed_at = @completed - interval '2 days', status = 'CLOSED' WHERE id = @id",
            ("completed", completed.UtcDateTime), ("id", rig.SessionId));
        string At(DateTimeOffset value) => Uri.EscapeDataString(value.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        Assert.Contains(saleId, Ids(await GetOkAsync(rig.Cashier.Client, $"{Search}&from={At(completed.AddHours(-1))}&to={At(completed.AddHours(1))}")));
    }

    [Fact]
    public async Task AnOnlineSale_IsStillSeenByItsCashier_AndNotByAnother()
    {
        var rig = await NewRigAsync();
        var (other, _, _) = await OtherCashierAsync(rig);
        var sale = await CompleteAsync(other, await SaleOfAsync(other, rig.Product), CashPayment("3500.0000"));

        Assert.False(await ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", IdOf(sale))));
        Assert.Contains(IdOf(sale), Ids(await GetOkAsync(other, Search)));
        Assert.DoesNotContain(IdOf(sale), Ids(await GetOkAsync(rig.Cashier.Client, Search)));
    }

    [Fact]
    public async Task ABroadViewer_SeesTheOnlineAndThePushedSalesOfEveryCashier()
    {
        var rig = await NewRigAsync();
        var (other, otherUser, _) = await OtherCashierAsync(rig);
        var pushed = await PushSaleClaimingAsync(rig, otherUser.Id, "OFF-VIS-3");
        var online = await CompleteAsync(other, await SaleOfAsync(other, rig.Product), CashPayment("3500.0000"));
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var all = Ids(await GetOkAsync(supervisor, Search));

        Assert.Contains(pushed, all);
        Assert.Contains(IdOf(online), all);
    }

    [Fact]
    public async Task TheBackfill_MarksOnlyTheSalesThatCarryASyncOnlyMarker()
    {
        var rig = await NewRigAsync();
        var (other, _, _) = await OtherCashierAsync(rig);
        var pushed = await PushSaleClaimingAsync(rig, rig.Cashier.User.Id, "OFF-VIS-4");
        var online = await CompleteAsync(other, await SaleOfAsync(other, rig.Product), CashPayment("3500.0000"));
        await ExecuteSqlAsync("UPDATE sales.sales SET offline_origin = true, client_created_at = now() WHERE id = @id", ("id", IdOf(online)));
        await ExecuteSqlAsync("UPDATE sales.sales SET sync_applied = false WHERE id IN (@a, @b)", ("a", pushed), ("b", IdOf(online)));

        await ExecuteSqlAsync(OpenPos.Modules.Sales.Infrastructure.Persistence.SyncAppliedBackfill.Sql);

        Assert.True(await ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", pushed)));
        Assert.False(await ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", IdOf(online))));
    }

    private Task RunBackfillJobAsync() =>
        WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "sync.sales-sync-applied-backfill").ExecuteAsync(CancellationToken.None));

    private async Task<Guid> PushHeuristicFreeSaleAsync(Rig rig, (Guid Id, string Prefix, long From, long To) block, int index)
    {
        var saleId = Guid.NewGuid();
        var op = Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", SaleDoc(rig, saleId, TicketOf(block.Prefix, block.From + index), [SaleLine(rig.Product, 3500m, 1m)], 3500m, block.Id, snapshot: null));
        Assert.Equal("APPLIED", StatusOf(await PushAsync(rig, op), 0));
        await ExecuteSqlAsync("UPDATE sales.sales SET sync_applied = false WHERE id = @id", ("id", saleId));
        return saleId;
    }

    private Task<bool> SyncAppliedAsync(Guid saleId) => ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", saleId));

    [Fact]
    public async Task TheRepairJob_MarksTheLegacySalesTheFirstTime_LeavesTheOnlineOneAlone_AndSetsTheMark()
    {
        await ExecuteSqlAsync("UPDATE sync.sync_settings SET sales_sync_applied_scanned_until = NULL");
        var rig = await NewRigAsync();
        var block = await ReserveBlockAsync(rig);
        var (other, _, _) = await OtherCashierAsync(rig);
        var first = await PushHeuristicFreeSaleAsync(rig, block, 1);
        var second = await PushHeuristicFreeSaleAsync(rig, block, 2);
        var online = await CompleteAsync(other, await SaleOfAsync(other, rig.Product), CashPayment("3500.0000"));
        await ExecuteSqlAsync("UPDATE sales.sales SET offline_origin = true, client_created_at = now() WHERE id = @id", ("id", IdOf(online)));

        await RunBackfillJobAsync();

        Assert.True(await SyncAppliedAsync(first));
        Assert.True(await SyncAppliedAsync(second));
        Assert.False(await ScalarAsync<bool>("SELECT sync_applied FROM sales.sales WHERE id = @id", ("id", IdOf(online))));
        Assert.Equal(
            await ScalarAsync<DateTime>("SELECT max(received_at) FROM sync.sync_operations WHERE type = 'sale.completed_offline'"),
            await ScalarAsync<DateTime>("SELECT sales_sync_applied_scanned_until FROM sync.sync_settings WHERE id = 1"));
    }

    [Fact]
    public async Task TheRepairJob_KeepsRunning_MarksASaleAnOldWriterLeftUnmarked_AndDoesNotRescanBeforeTheMargin()
    {
        await ExecuteSqlAsync("UPDATE sync.sync_settings SET sales_sync_applied_scanned_until = NULL");
        var rig = await NewRigAsync();
        var block = await ReserveBlockAsync(rig);
        var beforeWindow = await PushHeuristicFreeSaleAsync(rig, block, 3);
        await ExecuteSqlAsync("UPDATE sync.sync_operations SET received_at = now() - interval '2 hours' WHERE document_id = @id", ("id", beforeWindow));
        var inWindow = await PushHeuristicFreeSaleAsync(rig, block, 4);
        await RunBackfillJobAsync();
        var mark = await ScalarAsync<DateTime>("SELECT sales_sync_applied_scanned_until FROM sync.sync_settings WHERE id = 1");
        Assert.True(await SyncAppliedAsync(beforeWindow));
        Assert.True(await SyncAppliedAsync(inWindow));

        var late = await PushHeuristicFreeSaleAsync(rig, block, 5);
        await ExecuteSqlAsync("UPDATE sales.sales SET sync_applied = false WHERE id IN (@a, @b)", ("a", beforeWindow), ("b", inWindow));
        await RunBackfillJobAsync();

        Assert.True(await SyncAppliedAsync(late));
        Assert.True(await SyncAppliedAsync(inWindow));
        Assert.False(await SyncAppliedAsync(beforeWindow));
        Assert.True(await ScalarAsync<DateTime>("SELECT sales_sync_applied_scanned_until FROM sync.sync_settings WHERE id = 1") >= mark);
    }
}
