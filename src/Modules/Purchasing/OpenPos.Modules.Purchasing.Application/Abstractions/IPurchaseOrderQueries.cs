// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Read side of the purchase orders (Dapper), enriched with variant data from the Catalog contract.</summary>
public interface IPurchaseOrderQueries
{
    /// <summary>An order with its lines.</summary>
    /// <param name="id">Identifier of the order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The order, or null when it does not exist.</returns>
    Task<PurchaseOrderDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists orders.</summary>
    /// <param name="supplierId">Optional supplier filter.</param>
    /// <param name="branchId">Optional branch filter.</param>
    /// <param name="status">Optional status filter (upper case wire name).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of orders, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<PurchaseOrderDto>>> ListAsync(Guid? supplierId, Guid? branchId, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);
}
