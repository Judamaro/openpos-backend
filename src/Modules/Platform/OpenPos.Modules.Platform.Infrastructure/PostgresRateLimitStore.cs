// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>
/// Rate limit counters in <c>platform.rate_limit_counters</c>, shared by every replica of the API. Each increment is one atomic upsert on its own
/// short-lived pooled connection, outside the request's unit of work, with a short timeout so a slow database never stalls requests. Once a partition
/// has reached its limit the upsert matches no row and writes nothing, so a flood of rejected requests does not turn into a flood of writes.
/// </summary>
/// <param name="dataSource">The data source of the application role.</param>
internal sealed class PostgresRateLimitStore(NpgsqlDataSource dataSource) : IRateLimitStore
{
    private const string Sql =
        """
        INSERT INTO platform.rate_limit_counters (partition, window_start, count)
        VALUES (@partition, @window_start, 1)
        ON CONFLICT (partition, window_start) DO UPDATE SET count = rate_limit_counters.count + 1
        WHERE rate_limit_counters.count < @limit
        RETURNING count
        """;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <inheritdoc />
    public async Task<int> IncrementAsync(string partition, DateTimeOffset windowStart, int limit, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        await using var connection = await dataSource.OpenConnectionAsync(timeout.Token);
        await using var command = new NpgsqlCommand(Sql, connection) { CommandTimeout = (int)Timeout.TotalSeconds };
        command.Parameters.AddWithValue("partition", partition);
        command.Parameters.Add(new NpgsqlParameter("window_start", NpgsqlDbType.TimestampTz) { Value = windowStart.UtcDateTime });
        command.Parameters.AddWithValue("limit", limit);
        return await command.ExecuteScalarAsync(timeout.Token) is int count ? count : limit + 1;
    }
}
