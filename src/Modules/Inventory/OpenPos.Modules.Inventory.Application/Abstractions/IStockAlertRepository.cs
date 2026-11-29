// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the low-stock alert.</summary>
public interface IStockAlertRepository
{
    /// <summary>The alert (tracked), or null.</summary>
    /// <param name="id">Identifier of the alert.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The alert, or null when it does not exist.</returns>
    Task<StockAlert?> GetAsync(Guid id, CancellationToken cancellationToken);
}
