// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>Public API of Inventory for the dashboard (REP-03 RN-1): how many low-stock alerts are active.</summary>
public interface IStockAlertQuery
{
    /// <summary>Counts the ACTIVE stock alerts (INV-03).</summary>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of active alerts.</returns>
    Task<int> CountActiveAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default);
}
