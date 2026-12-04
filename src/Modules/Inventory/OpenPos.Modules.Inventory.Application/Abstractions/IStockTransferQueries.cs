// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Read side of the stock transfers (Dapper), enriched with variant data from the Catalog contract.</summary>
public interface IStockTransferQueries
{
    /// <summary>A transfer with its lines.</summary>
    /// <param name="id">Identifier of the transfer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transfer, or null when it does not exist.</returns>
    Task<StockTransferDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Transfers newest first.</summary>
    /// <param name="branchId">Branch involved, or null for every transfer.</param>
    /// <param name="direction">IN, OUT or null for either (only with a branch).</param>
    /// <param name="status">Optional status filter (upper case).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of transfers, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<StockTransferDto>>> ListAsync(Guid? branchId, string? direction, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);
}
