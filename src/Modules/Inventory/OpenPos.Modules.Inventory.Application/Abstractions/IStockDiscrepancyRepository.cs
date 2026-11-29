// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the stock discrepancy aggregate.</summary>
public interface IStockDiscrepancyRepository
{
    /// <summary>The discrepancy (tracked), or null.</summary>
    /// <param name="id">Identifier of the discrepancy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The discrepancy, or null when it does not exist.</returns>
    Task<StockDiscrepancy?> GetAsync(Guid id, CancellationToken cancellationToken);
}
