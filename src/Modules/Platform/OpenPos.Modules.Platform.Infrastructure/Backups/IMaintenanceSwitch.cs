// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Turns maintenance mode on and off (the <c>maintenance_mode</c> flag of <c>platform.system_state</c>, committed immediately).</summary>
internal interface IMaintenanceSwitch
{
    /// <summary>Writes the flag and makes this process see it at once; other processes see it within a second.</summary>
    /// <param name="active">The new state.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the flag is written.</returns>
    Task SetAsync(bool active, CancellationToken cancellationToken);
}
