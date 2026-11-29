// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Migrations;

/// <summary>
/// Runs every registered <see cref="IModuleMigrator"/> in order while holding a PostgreSQL advisory lock,
/// so concurrent replicas (api, worker, cli) never migrate at the same time (spec OSS-01).
/// </summary>
/// <param name="migrators">Every registered module migrator.</param>
/// <param name="settings">Connection strings of the application and of the (optional) migrations role.</param>
/// <param name="logger">Logger of the runner.</param>
public sealed class MigrationRunner(IEnumerable<IModuleMigrator> migrators, DatabaseSettings settings, ILogger<MigrationRunner> logger)
{
    /// <summary>"OPOSMIGR" as a bigint: stable key of the migration lock.</summary>
    public const long AdvisoryLockKey = 0x4F504F534D494752;

    private const int MaxConnectionAttempts = 10;

    /// <summary>Applies the pending migrations of every module, in order, under the advisory lock.</summary>
    /// <param name="cancellationToken">Token that cancels the run.</param>
    /// <returns>A task that completes when every module is migrated.</returns>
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
            foreach (var migrator in migrators.OrderBy(migrator => migrator.Order).ThenBy(migrator => migrator.Module, StringComparer.Ordinal))
            {
                logger.LogInformation("Applying migrations for module {Module}", migrator.Module);
                await migrator.MigrateAsync(settings.MigrationString, cancellationToken);
            }

            await ApplyAppRolePasswordAsync(connection, cancellationToken);
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
            unlock.Parameters.AddWithValue("key", AdvisoryLockKey);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    /// <summary>True when every module has no pending migration. Uses the application connection (it can read the history tables).</summary>
    /// <param name="cancellationToken">Token that cancels the check.</param>
    /// <returns><see langword="true"/> when no module has pending migrations.</returns>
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

    private async Task ApplyAppRolePasswordAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(settings.AppRolePassword))
        {
            return;
        }

        // The role is created NOLOGIN by the first migration; the password turns it into the login role the application runs with.
        await using var build = new NpgsqlCommand("SELECT format('ALTER ROLE openpos_app LOGIN PASSWORD %L', @password::text)", connection);
        build.Parameters.AddWithValue("password", settings.AppRolePassword);
        var statement = await build.ExecuteScalarAsync(cancellationToken) as string;
        if (statement is null)
        {
            return;
        }

        await using var alter = new NpgsqlCommand(statement, connection);
        await alter.ExecuteNonQueryAsync(cancellationToken);
        logger.LogInformation("The openpos_app role can now log in");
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
            catch (Exception exception) when (attempt < MaxConnectionAttempts && exception is NpgsqlException or System.Net.Sockets.SocketException or TimeoutException)
            {
                await connection.DisposeAsync();
                logger.LogWarning("Database not reachable (attempt {Attempt}/{Max}): {Message}", attempt, MaxConnectionAttempts, exception.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }
}
