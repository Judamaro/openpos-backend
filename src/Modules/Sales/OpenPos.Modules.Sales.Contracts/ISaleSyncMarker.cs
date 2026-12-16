// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>Lets Sync tell Sales which sales a terminal pushed, for the ones that existed before <c>sales.sales.sync_applied</c> (ADR 0017 section 15).</summary>
public interface ISaleSyncMarker
{
    /// <summary>Sets <c>sync_applied</c> on the sales that do not have it yet; the ids that do not exist are ignored. Idempotent.</summary>
    /// <param name="saleIds">The sales a terminal pushed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many sales changed.</returns>
    Task<int> MarkSyncAppliedAsync(IReadOnlyCollection<Guid> saleIds, CancellationToken cancellationToken = default);
}
