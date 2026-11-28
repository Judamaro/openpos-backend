// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the stock adjustment aggregate.</summary>
public interface IAdjustmentRepository
{
    /// <summary>Tracks a new adjustment.</summary>
    /// <param name="adjustment">The adjustment to insert.</param>
    void Add(StockAdjustment adjustment);

    /// <summary>The adjustment with its lines (tracked), or null.</summary>
    /// <param name="id">Identifier of the adjustment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The adjustment, or null when it does not exist.</returns>
    Task<StockAdjustment?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Next consecutive number of the branch (row-locked counter: gap-free because it shares the transaction).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next adjustment number.</returns>
    Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>Whether an adjustment with the identifier exists.</summary>
    /// <param name="id">Identifier to look up.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when it exists.</returns>
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
}
