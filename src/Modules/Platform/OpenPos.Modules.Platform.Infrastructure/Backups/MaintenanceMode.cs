// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// Maintenance mode (SEG-02 RN-5): a flag in <c>platform.system_state</c> read by the API middleware (cached for one second) and written, outside any
/// request transaction, by a restore. A restore never truncates the flag, so it survives the reload.
/// </summary>
/// <param name="dataSource">The data source used outside request transactions.</param>
/// <param name="time">The time source of the cache.</param>
internal sealed class MaintenanceMode(NpgsqlDataSource dataSource, TimeProvider time) : IMaintenanceModeProvider, IMaintenanceSwitch
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(1);
    private readonly Lock _gate = new();
    private bool _active;
    private DateTimeOffset _validUntil = DateTimeOffset.MinValue;

    /// <inheritdoc />
    public async Task<bool> IsActiveAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (time.GetUtcNow() < _validUntil)
            {
                return _active;
            }
        }

        await using var command = dataSource.CreateCommand("SELECT value FROM platform.system_state WHERE key = @key");
        command.Parameters.AddWithValue("key", SystemStateKeys.MaintenanceMode);
        var value = await command.ExecuteScalarAsync(cancellationToken) as string;
        var active = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        lock (_gate)
        {
            _active = active;
            _validUntil = time.GetUtcNow() + CacheFor;
        }

        return active;
    }

    /// <inheritdoc />
    public async Task SetAsync(bool active, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            INSERT INTO platform.system_state (key, value, updated_at) VALUES (@key, @value, now())
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = now()
            """);
        command.Parameters.AddWithValue("key", SystemStateKeys.MaintenanceMode);
        command.Parameters.AddWithValue("value", active ? "true" : "false");
        await command.ExecuteNonQueryAsync(cancellationToken);
        lock (_gate)
        {
            _active = active;
            _validUntil = time.GetUtcNow() + CacheFor;
        }
    }
}
