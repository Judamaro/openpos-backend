// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-01 RN-7: the purge of DRAFTs inactive for more than 24 hours.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesPurgeTests(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    private Task RunJobAsync() => WithScopeAsync(async sp =>
    {
        var job = sp.GetServices<IScheduledJob>().Single(job => job.Name == "sales.draft-purge");
        await job.ExecuteAsync(CancellationToken.None);
    });

    private Task<long> CountAsync(string status) => ScalarAsync<long>("SELECT count(*) FROM sales.sales WHERE status = @s", ("s", status));

    private async Task<JsonNode> DraftWithLineAsync(Till till, Product product) =>
        await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

    [Fact]
    public async Task PurgeJob_WithStaleDrafts_DiscardsThoseWithLinesAndDeletesEmptyOnes()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa");
        var withLines = await DraftWithLineAsync(till, product);
        var empty = await NewSaleAsync(till.Client);

        Clock.Advance(TimeSpan.FromHours(25));
        var fresh = await NewSaleAsync(till.Client);
        await RunJobAsync();

        Assert.Equal("DISCARDED", (await SaleStatusAsync(withLines)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales WHERE id = @id", ("id", IdOf(empty)))));
        Assert.Equal("DRAFT", (await SaleStatusAsync(fresh)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(withLines)))));

        Assert.Equal(1, (await OutboxCountAsync("sale.discarded")));
        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discarded'"))!)!;
        Assert.Equal("EXPIRED", payload["reason"]!.GetValue<string>());
        Assert.Equal(IdOf(withLines), payload["sale_id"]!.GetValue<Guid>());
        Assert.Equal(1, payload["line_count"]!.GetValue<int>());
    }

    [Fact]
    public async Task PurgeJob_WithRecentActivity_KeepsDraft()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa");
        var sale = await DraftWithLineAsync(till, product);

        Clock.Advance(TimeSpan.FromHours(23));
        await RunJobAsync();
        Assert.Equal(1, (await CountAsync("DRAFT")));

        // An edit 23 hours in; 23 more hours later (46 h after creation) it is still within 24 h of its last activity.
        sale = await AddAsync(till.Client, sale, product);
        Clock.Advance(TimeSpan.FromHours(23));
        await RunJobAsync();
        Assert.Equal(1, (await CountAsync("DRAFT")));

        Clock.Advance(TimeSpan.FromHours(2));
        await RunJobAsync();
        Assert.Equal(0, (await CountAsync("DRAFT")));
        Assert.Equal(1, (await CountAsync("DISCARDED")));
    }

    [Fact]
    public async Task PurgeJob_AfterPurge_LetsCashSessionClose()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa");
        var discarded = await DraftWithLineAsync(till, product);
        discarded = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(discarded)}/discard", VersionOf(discarded)));
        var stale = await DraftWithLineAsync(till, product);

        Clock.Advance(TimeSpan.FromHours(30));
        await RunJobAsync();

        Assert.Equal("DISCARDED", (await SaleStatusAsync(discarded)));
        Assert.Equal("DISCARDED", (await SaleStatusAsync(stale)));
        Assert.Equal(2, (await OutboxCountAsync("sale.discarded")));

        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "100000.0000", "50000.0000")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(till.Client, till.SessionId)).StatusCode);
    }

    [Fact]
    public async Task PurgeJob_WithManyStaleDrafts_DrainsBatches()
    {
        var till = await OpenTillAsync();
        for (var i = 0; i < 5; i++)
        {
            await NewSaleAsync(till.Client);
        }

        Clock.Advance(TimeSpan.FromHours(26));
        var first = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PurgeStaleDraftsCommand(2)));
        Assert.True(first.IsSuccess);
        Assert.Equal(new PurgeResult(0, 2), first.Value);
        Assert.Equal(3, (await CountAsync("DRAFT")));

        await RunJobAsync();
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales")));
    }

    [Fact]
    public async Task PurgeJob_WithLockedDraft_SkipsIt()
    {
        var till = await OpenTillAsync();
        var sale = await NewSaleAsync(till.Client);
        Clock.Advance(TimeSpan.FromHours(30));

        await using (var connection = new NpgsqlConnection(Fixture.ConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using (var lockRow = new NpgsqlCommand("SELECT id FROM sales.sales WHERE id = @id FOR UPDATE", connection, transaction))
            {
                lockRow.Parameters.AddWithValue("id", IdOf(sale));
                await lockRow.ExecuteScalarAsync();
            }

            await RunJobAsync();
            await transaction.RollbackAsync();
        }

        Assert.Equal(1, (await CountAsync("DRAFT")));
        await RunJobAsync();
        Assert.Equal(0, (await CountAsync("DRAFT")));
    }
}
