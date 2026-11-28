// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary><see cref="ISystemStateStore"/> over <c>platform.system_state</c> on the shared session (joins the current transaction).</summary>
/// <param name="session">The shared database session.</param>
internal sealed class SystemStateStore(IDbSession session) : ISystemStateStore
{
    /// <inheritdoc />
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        session.QuerySingleOrDefaultAsync<string>("SELECT value FROM platform.system_state WHERE key = @key", new { key }, cancellationToken);

    /// <inheritdoc />
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            """
            INSERT INTO platform.system_state (key, value, updated_at) VALUES (@key, @value, now())
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = now()
            """,
            new { key, value },
            cancellationToken);
}
