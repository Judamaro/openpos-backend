// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// O5 load check of the push (OFF-02): ten terminals of two registers push 500 offline sales each at the same time, the first 200 with numbers of a reserved block and
/// the rest provisional. Nothing is lost or duplicated, the numbers are unique per register and the stock and the cash agree with the sum of the sales.
/// </summary>
public sealed class SyncLoadTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    private const int Terminals = 10;
    private const int SalesPerTerminal = 500;
    private const int BatchSize = 100;
    private const int BlockSize = 200; // the default of ticket_block_size

    [Fact]
    public async Task Ten_terminals_pushing_500_sales_each_at_once_lose_and_duplicate_nothing()
    {
        var product = await TrackedProductAsync("Carga", "3500.0000", (Terminals * SalesPerTerminal * 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var admin = product.Admin;
        var setup = await CompleteSetupAsync();
        var second = await OkAsync(await PostAsync(admin, "/api/v1/registers", new { branch_id = setup.BranchId, code = "C2", name = "Caja 2", ticket_prefix = "B-", next_ticket_number = 1 }), HttpStatusCode.Created);
        var registers = new[] { setup.RegisterId, IdOf(second) };

        var user = await CreateUserAsync("cajero");
        var rigs = new List<Rig>();
        foreach (var registerId in registers)
        {
            Guid? sessionId = null;
            for (var index = 0; index < Terminals / registers.Length; index++)
            {
                var (terminalId, deviceToken) = await PairTerminalAsync(admin, registerId);
                if (sessionId is null)
                {
                    var client = await SignInAsync(user, deviceToken);
                    sessionId = IdOf(await OpenAsync(client, registerId));
                }

                rigs.Add(new Rig(new CashierSession(admin, user, terminalId, deviceToken, setup.BranchId, registerId), sessionId.Value, product.Product));
            }
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var statuses = await Task.WhenAll(rigs.Select(PushAllAsync));
        stopwatch.Stop();
        TestContext.Current.SendDiagnosticMessage($"LOAD {Terminals} terminals x {SalesPerTerminal} sales = {Terminals * SalesPerTerminal} sales in {stopwatch.Elapsed.TotalSeconds:F1} s ({Terminals * SalesPerTerminal / stopwatch.Elapsed.TotalSeconds:F0} sales/s)");

        const int total = Terminals * SalesPerTerminal;
        Assert.All(statuses.SelectMany(list => list), status => Assert.Equal("APPLIED", status));
        Assert.Equal(total, await SalesCountAsync());
        Assert.Equal(total, await ScalarAsync<long>("SELECT count(DISTINCT id) FROM sales.sales"));
        Assert.Equal(total, await ScalarAsync<long>("SELECT count(*) FROM (SELECT DISTINCT register_id, ticket_number FROM sales.sales) numbers"));
        Assert.Equal(total, await CountAsync("sync.sync_operations", "status = 'APPLIED'"));
        Assert.Equal(0, await CountAsync("sync.sync_conflicts"));
        Assert.Equal(total, await CountAsync("sales.payments"));
        Assert.Equal(total, await CountAsync("cash.cash_session_entries", "type = 'SALE_PAYMENT'"));
        Assert.Equal(total * 3500m, await ScalarAsync<decimal>("SELECT coalesce(sum(amount), 0) FROM cash.cash_session_entries WHERE type = 'SALE_PAYMENT'"));
        Assert.Equal(total, await CountAsync("inventory.stock_movements", "type = 'SALE'"));
        Assert.Equal((total * 2m) - total, await StockAsync(product.BranchId, product.Product.VariantId));
        Assert.Equal(Terminals, await CountAsync("organization.ticket_number_blocks", "exhausted_at IS NOT NULL"));
        Assert.Equal(Terminals * (SalesPerTerminal - BlockSize), await CountAsync("sales.sales", "provisional_ticket_number IS NOT NULL"));
    }

    /// <summary>Reserves a block, then pushes the 500 sales of a terminal in lots of 100 and returns the status of each one.</summary>
    private async Task<List<string>> PushAllAsync(Rig rig)
    {
        var block = await ReserveBlockAsync(rig);
        var start = DateTimeOffset.UtcNow.AddHours(-2);
        var operations = Enumerable.Range(0, SalesPerTerminal)
            .Select(index => index < BlockSize
                ? SimpleSaleOp(rig, OpIdAt(start.AddMilliseconds(index)), TicketOf(block.Prefix, block.From + index), blockId: block.Id)
                : SimpleSaleOp(rig, OpIdAt(start.AddMilliseconds(index)), $"OFF-{rig.TerminalId:N}-{index}"))
            .ToArray();
        var statuses = new List<string>(SalesPerTerminal);
        foreach (var lot in operations.Chunk(BatchSize))
        {
            var response = await PushAsync(rig, lot);
            statuses.AddRange(Enumerable.Range(0, lot.Length).Select(index => StatusOf(response, index)));
        }

        return statuses;
    }

    private async Task<HttpClient> SignInAsync(TestUser user, string deviceToken)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add(DeviceTokenHeader, deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());
        return client;
    }
}
