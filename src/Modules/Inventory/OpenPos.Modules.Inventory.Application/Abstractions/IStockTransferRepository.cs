// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the stock transfer aggregate.</summary>
public interface IStockTransferRepository
{
    /// <summary>Tracks a new transfer.</summary>
    /// <param name="transfer">The transfer to insert.</param>
    void Add(StockTransfer transfer);

    /// <summary>
    /// Takes <c>SELECT ... FOR UPDATE</c> on the transfer row, then loads it with its lines (tracked), so two simultaneous dispatches or receipts
    /// queue up and the second sees the new status.
    /// </summary>
    /// <param name="id">Identifier of the transfer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transfer, or null when it does not exist.</returns>
    Task<StockTransfer?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Next global consecutive number (row-locked counter, gap-free because it shares the transaction).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next transfer number.</returns>
    Task<long> NextNumberAsync(CancellationToken cancellationToken);
}
