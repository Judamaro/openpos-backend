// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Read side of the suppliers (Dapper), enriched with variant data from the Catalog contract.</summary>
public interface ISupplierQueries
{
    /// <summary>Lists suppliers.</summary>
    /// <param name="q">Text to search in the name, tax id and code.</param>
    /// <param name="status">Optional status (upper case).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of suppliers, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<SupplierDto>>> ListAsync(string? q, string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>A supplier.</summary>
    /// <param name="id">Identifier of the supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supplier, or null when it does not exist.</returns>
    Task<SupplierDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A page of the variants a supplier sells.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of relations, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<SupplierProductDto>>> ListProductsAsync(Guid supplierId, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>Some relations of a supplier by variant, in the same shape as the list.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The relations found.</returns>
    Task<IReadOnlyList<SupplierProductDto>> GetProductsAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);
}
