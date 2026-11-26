// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Options;

namespace OpenPos.Infrastructure.Migrations;

/// <summary>
/// Runs every registered <see cref="IModuleMigrator"/> in order while holding a PostgreSQL advisory lock,
/// so concurrent replicas (api, worker, cli) never migrate at the same time (spec OSS-01).
/// </summary>
public sealed class MigrationRunner(IEnumerable<IModuleMigrator> migrators, DatabaseSettings settings, ILogger<MigrationRunner> logger)
{
    /// <summary>"OPOSMIGR" as a bigint: stable key of the migration lock.</summary>
    public const long AdvisoryLockKey = 0x4F504F534D494752;

    private const int MaxConnectionAttempts = 10;

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenWithRetryAsync(cancellationToken);
        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_lock(@key)", connection))
        {
            lockCommand.Parameters.AddWithValue("key", AdvisoryLockKey);
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        try
        {
            foreach (var migrator in migrators.OrderBy(m => m.Order).ThenBy(m => m.Module, StringComparer.Ordinal))
            {
                logger.LogInformation("Applying migrations for module {Module}", migrator.Module);
                await migrator.MigrateAsync(settings.MigrationString, cancellationToken);
            }
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
            unlock.Parameters.AddWithValue("key", AdvisoryLockKey);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    /// <summary>True when every module has no pending migration. Uses the application connection (it can read the history tables).</summary>
    public async Task<bool> IsUpToDateAsync(CancellationToken cancellationToken = default)
    {
        foreach (var migrator in migrators)
        {
            if (!await migrator.IsUpToDateAsync(settings.ConnectionString, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<NpgsqlConnection> OpenWithRetryAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connection = new NpgsqlConnection(settings.MigrationString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (Exception ex) when (attempt < MaxConnectionAttempts && ex is NpgsqlException or System.Net.Sockets.SocketException or TimeoutException)
            {
                await connection.DisposeAsync();
                logger.LogWarning("Database not reachable (attempt {Attempt}/{Max}): {Message}", attempt, MaxConnectionAttempts, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }
}
