// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Persistence port of the purchase order aggregate.</summary>
public interface IPurchaseOrderRepository
{
    /// <summary>Tracks a new order.</summary>
    /// <param name="order">The order to insert.</param>
    void Add(PurchaseOrder order);

    /// <summary>
    /// Takes <c>SELECT ... FOR UPDATE</c> on the order row, then loads it with its lines (tracked). Every transition and every posted receipt starts
    /// here, so two receipts against the same order line are serialized and the second sees the quantities of the first.
    /// </summary>
    /// <param name="id">Identifier of the order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The order, or null when it does not exist.</returns>
    Task<PurchaseOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Takes <c>FOR SHARE</c> on the order row and loads it with its lines (not tracked): a receipt draft cannot race with a cancellation.</summary>
    /// <param name="id">Identifier of the order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The order, or null when it does not exist.</returns>
    Task<PurchaseOrder?> GetSharedAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Next global consecutive number (row-locked counter, gap-free because it shares the transaction).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next purchase order number.</returns>
    Task<long> NextNumberAsync(CancellationToken cancellationToken);
}
