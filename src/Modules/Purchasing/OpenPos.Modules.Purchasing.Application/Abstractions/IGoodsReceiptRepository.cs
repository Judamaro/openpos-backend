// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Persistence port of the goods receipt aggregate.</summary>
public interface IGoodsReceiptRepository
{
    /// <summary>Tracks a new receipt.</summary>
    /// <param name="receipt">The receipt to insert.</param>
    void Add(GoodsReceipt receipt);

    /// <summary>Reads, without locking, whether a receipt exists and which order it belongs to (the post locks the order before the receipt).</summary>
    /// <param name="id">Identifier of the receipt.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the receipt exists and its order id (null for a direct receipt).</returns>
    Task<(Guid? PurchaseOrderId, bool Exists)> PeekAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Takes <c>SELECT ... FOR UPDATE</c> on the receipt row, then loads it with its lines (tracked).</summary>
    /// <param name="id">Identifier of the receipt.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The receipt, or null when it does not exist.</returns>
    Task<GoodsReceipt?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Next global consecutive number (row-locked counter, gap-free because it shares the transaction).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next goods receipt number.</returns>
    Task<long> NextNumberAsync(CancellationToken cancellationToken);
}
