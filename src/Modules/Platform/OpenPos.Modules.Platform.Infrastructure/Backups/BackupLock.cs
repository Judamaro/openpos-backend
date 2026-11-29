// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// Session-level PostgreSQL advisory lock that makes backups and restores exclusive (<c>BACKUP_IN_PROGRESS</c>). It is held on a dedicated connection until
/// disposed, and is released by the server if the process dies.
/// </summary>
internal sealed class BackupLock : IAsyncDisposable
{
    /// <summary>"OPOSBKUP" as a bigint: key of the backup lock.</summary>
    public const long AdvisoryLockKey = 0x4F504F53424B5550;

    private readonly NpgsqlConnection _connection;

    private BackupLock(NpgsqlConnection connection) => _connection = connection;

    /// <summary>Tries to take the lock without waiting.</summary>
    /// <param name="dataSource">Source of the dedicated connection.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The held lock, or null when another backup or restore holds it.</returns>
    public static async Task<BackupLock?> TryAcquireAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
    {
        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
        command.Parameters.AddWithValue("key", AdvisoryLockKey);
        if (await command.ExecuteScalarAsync(cancellationToken) is true)
        {
            return new BackupLock(connection);
        }

        await connection.DisposeAsync();
        return null;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", _connection);
            command.Parameters.AddWithValue("key", AdvisoryLockKey);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
        finally
        {
            await _connection.DisposeAsync();
        }
    }
}
