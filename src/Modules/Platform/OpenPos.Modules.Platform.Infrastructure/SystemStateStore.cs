// SPDX-License-Identifier: AGPL-3.0-or-later
using Npgsql;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.Web.SetupGate;

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary><see cref="ISystemStateStore"/> over <c>platform.system_state</c> on the shared session (joins the current transaction).</summary>
internal sealed class SystemStateStore(IDbSession session) : ISystemStateStore
{
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        session.QuerySingleOrDefaultAsync<string>("SELECT value FROM platform.system_state WHERE key = @key", new { key }, cancellationToken);

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            """
            INSERT INTO platform.system_state (key, value, updated_at) VALUES (@key, @value, now())
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = now()
            """,
            new { key, value },
            cancellationToken);
}

/// <summary>
/// Placeholder <see cref="ISetupStatusProvider"/> reading the <c>setup_completed</c> flag of <c>platform.system_state</c>.
/// The Organization module (F1) writes the flag when the wizard completes and may replace this provider.
/// </summary>
internal sealed class SystemStateSetupStatusProvider(NpgsqlDataSource dataSource) : ISetupStatusProvider
{
    public async Task<bool> IsSetupCompletedAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT value FROM platform.system_state WHERE key = @key");
        command.Parameters.AddWithValue("key", SystemStateKeys.SetupCompleted);
        var value = await command.ExecuteScalarAsync(cancellationToken) as string;
        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }
}
