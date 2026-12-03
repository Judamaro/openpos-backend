// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-01 RN-3 across replicas: the Postgres rate limit store is shared by hosts on the same database, fails open and is purged by the worker.</summary>
[Collection(ApiCollection.Name)]
public sealed class DistributedRateLimitTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task AvoidTheMinuteBoundaryAsync()
    {
        var seconds = DateTimeOffset.UtcNow.Second;
        if (seconds > 50)
        {
            await Task.Delay(TimeSpan.FromSeconds(61 - seconds));
        }
    }

    private sealed class FailingRateLimitStore : IRateLimitStore
    {
        public Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, CancellationToken cancellationToken = default) =>
            throw new NpgsqlException("the rate limit store is down");
    }

    [Fact]
    public async Task TwoReplicasOnTheSameDatabase_ShareTheLimit()
    {
        await AvoidTheMinuteBoundaryAsync();
        await SetSetupCompletedAsync();
        using var replicaA = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicPerMinute", "4"));
        using var replicaB = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicPerMinute", "4"));
        using var clientA = replicaA.CreateClient();
        using var clientB = replicaB.CreateClient();

        var statuses = new List<HttpStatusCode>();
        foreach (var client in new[] { clientA, clientB, clientA, clientB, clientA, clientB })
        {
            statuses.Add((await client.GetAsync("/api/v1/_probe/public")).StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses.ToArray());
        Assert.Equal(6, await ScalarAsync<int>("SELECT count FROM platform.rate_limit_counters"));
    }

    [Fact]
    public async Task MemoryStore_KeepsTheCountPerReplica()
    {
        await AvoidTheMinuteBoundaryAsync();
        await SetSetupCompletedAsync();
        Action<IWebHostBuilder> memory = builder =>
        {
            builder.UseSetting("RateLimiting:PublicPerMinute", "2");
            builder.UseSetting("RateLimiting:Store", "Memory");
        };
        using var replicaA = Fixture.Factory.WithWebHostBuilder(memory);
        using var replicaB = Fixture.Factory.WithWebHostBuilder(memory);

        var statuses = new List<HttpStatusCode>();
        foreach (var replica in new[] { replicaA, replicaB })
        {
            using var client = replica.CreateClient();
            for (var call = 0; call < 2; call++)
            {
                statuses.Add((await client.GetAsync("/api/v1/_probe/public")).StatusCode);
            }
        }

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.rate_limit_counters"));
    }

    [Fact]
    public async Task WhenTheStoreFails_RequestsAreLetThrough()
    {
        await SetSetupCompletedAsync();
        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:PublicPerMinute", "1");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IRateLimitStore>();
                services.AddSingleton<IRateLimitStore, FailingRateLimitStore>();
            });
        });
        using var client = factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < 3; call++)
        {
            statuses.Add((await client.GetAsync("/api/v1/_probe/public")).StatusCode);
        }

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
    }

    [Fact]
    public async Task PurgeJob_DeletesCountersOlderThanAnHourAndKeepsTheRecentOnes()
    {
        await ExecuteSqlAsync(
            """
            INSERT INTO platform.rate_limit_counters (partition, window_start, count) VALUES
              ('ip:old', now() - interval '2 hours', 5),
              ('ip:older', now() - interval '3 days', 1),
              ('ip:recent', now() - interval '10 minutes', 7),
              ('ip:now', now(), 1)
            """);

        await WithScopeAsync(async services =>
        {
            var job = services.GetServices<IScheduledJob>().Single(candidate => candidate.Name == "platform.rate-limit-purge");
            await job.ExecuteAsync(CancellationToken.None);
        });

        var remaining = new List<string>();
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT partition FROM platform.rate_limit_counters ORDER BY partition", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            remaining.Add(reader.GetString(0));
        }

        Assert.Equal(["ip:now", "ip:recent"], remaining.ToArray());
    }

    [Fact]
    public async Task ApplicationRole_CanCountAndPurgeTheTable()
    {
        await using var connection = new NpgsqlConnection(Fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants WHERE grantee = 'openpos_app' AND table_schema = 'platform' AND table_name = 'rate_limit_counters'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", (string?)await command.ExecuteScalarAsync());
    }
}
