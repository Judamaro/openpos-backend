// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Read side of the goods receipts (Dapper), enriched with variant data from the Catalog contract.</summary>
public interface IGoodsReceiptQueries
{
    /// <summary>A receipt with its lines.</summary>
    /// <param name="id">Identifier of the receipt.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The receipt, or null when it does not exist.</returns>
    Task<GoodsReceiptDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists receipts.</summary>
    /// <param name="supplierId">Optional supplier filter.</param>
    /// <param name="purchaseOrderId">Optional purchase order filter.</param>
    /// <param name="status">Optional status filter (upper case).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of receipts, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<GoodsReceiptDto>>> ListAsync(Guid? supplierId, Guid? purchaseOrderId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);
}
