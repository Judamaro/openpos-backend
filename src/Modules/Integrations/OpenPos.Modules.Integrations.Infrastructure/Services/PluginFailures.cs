// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Puts an ACTIVE plugin in ERROR (API-03 RN-4), inside the transaction of the caller: audit, <c>plugin.failed</c> and the status change.</summary>
internal static class PluginFailures
{
    /// <summary>Marks the plugin failed when it is ACTIVE.</summary>
    /// <param name="services">The scope the caller runs in.</param>
    /// <param name="session">The database session (with the transaction of the caller).</param>
    /// <param name="pluginId">The plugin.</param>
    /// <param name="reason">Why it failed.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the plugin changed to ERROR; false when it was not ACTIVE.</returns>
    public static async Task<bool> FailAsync(IServiceProvider services, IDbSession session, string pluginId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changed = await session.ExecuteAsync(
            "UPDATE integrations.plugins SET status = 'ERROR', version = version + 1, updated_at = @now WHERE id = @id AND status = 'ACTIVE'",
            new { id = pluginId, now = now.UtcDateTime },
            cancellationToken);
        if (changed == 0)
        {
            return false;
        }

        await services.GetRequiredService<IAuditLog>().RecordAsync(new AuditEntry("integrations.plugin.failed", "plugin", pluginId, After: new { reason }), cancellationToken);
        await services.GetRequiredService<IEventBus>().PublishAsync(new PluginFailed(pluginId, reason), cancellationToken: cancellationToken);
        return true;
    }
}
