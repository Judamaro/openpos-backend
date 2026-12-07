// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The fan-out of the outbox against a concurrent disable of the subscription, interleaved on two explicit transactions with the SQL the code runs.</summary>
[Collection(ApiCollection.Name)]
public sealed class WebhookFanOutRaceTests(OpenPosFixture fixture) : WebhookTestBase(fixture)
{
    private const string Disable = "UPDATE integrations.webhook_subscriptions SET status = 'DISABLED', version = version + 1 WHERE id = @id";

    private async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> BeginAsync()
    {
        var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        return (connection, await connection.BeginTransactionAsync());
    }

    private static async Task<List<Guid>> SelectLockedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id)
    {
        await using var command = new NpgsqlCommand(WebhookFanOutObserver.LockMatchingSql, connection, transaction);
        command.Parameters.AddWithValue("ids", new[] { id });
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<Guid>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static Task InsertDeliveryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid subscriptionId)
    {
        var now = DateTime.UtcNow;
        return ExecuteAsync(
            connection,
            transaction,
            WebhookDeliveryStore.InsertSql,
            ("Id", Guid.CreateVersion7()),
            ("SubscriptionId", subscriptionId),
            ("EventId", Guid.CreateVersion7()),
            ("EventType", "test.happened"),
            ("EntityKey", "E"),
            ("OccurredAt", now),
            ("BranchId", DBNull.Value),
            ("ActorId", DBNull.Value),
            ("SchemaVersion", 1),
            ("Payload", "{}"),
            ("Now", now));
    }

    private async Task<Guid> NewWebhookAsync()
    {
        var admin = await CreateAdminClientAsync();
        return WebhookId(await CreateWebhookAsync(admin, "https://203.0.113.9/hook", "sale.completed"));
    }

    private Task<long> PendingAsync(Guid id) =>
        CountAsync("integrations.webhook_deliveries", $"subscription_id = '{id}' AND status IN ('PENDING', 'RETRYING')");

    [Fact]
    public async Task FanOutHoldingTheSubscriptionFirst_MakesTheDisableWaitAndThenCancelItsDelivery()
    {
        var id = await NewWebhookAsync();
        var (fanOut, fanOutTx) = await BeginAsync();
        var (disabler, disablerTx) = await BeginAsync();
        await using (fanOut)
        await using (disabler)
        {
            Assert.Contains(id, await SelectLockedAsync(fanOut, fanOutTx, id));
            await InsertDeliveryAsync(fanOut, fanOutTx, id);

            var disabling = ExecuteAsync(disabler, disablerTx, Disable, ("id", id));
            await Task.Delay(500);
            Assert.False(disabling.IsCompleted, "the disable must wait for the fan-out that holds the subscription");

            await fanOutTx.CommitAsync();
            await disabling.WaitAsync(TimeSpan.FromSeconds(10));
            await ExecuteAsync(disabler, disablerTx, WebhookDeliveryStore.CancelSql, ("subscriptionId", id), ("now", DateTime.UtcNow));
            await disablerTx.CommitAsync();
        }

        Assert.Equal(0, await PendingAsync(id));
        Assert.Equal(1, await CountAsync("integrations.webhook_deliveries", $"subscription_id = '{id}' AND status = 'CANCELLED'"));
    }

    [Fact]
    public async Task DisableFirst_MakesTheFanOutSkipTheSubscriptionAfterWaiting()
    {
        var id = await NewWebhookAsync();
        var (disabler, disablerTx) = await BeginAsync();
        var (fanOut, fanOutTx) = await BeginAsync();
        await using (fanOut)
        await using (disabler)
        {
            await ExecuteAsync(disabler, disablerTx, Disable, ("id", id));
            await ExecuteAsync(disabler, disablerTx, WebhookDeliveryStore.CancelSql, ("subscriptionId", id), ("now", DateTime.UtcNow));

            var selecting = SelectLockedAsync(fanOut, fanOutTx, id);
            await Task.Delay(500);
            Assert.False(selecting.IsCompleted, "the fan-out must wait for the disable that holds the subscription");

            await disablerTx.CommitAsync();
            var selected = await selecting.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.DoesNotContain(id, selected);
            await fanOutTx.CommitAsync();
        }

        Assert.Equal(0, await PendingAsync(id));
    }
}
