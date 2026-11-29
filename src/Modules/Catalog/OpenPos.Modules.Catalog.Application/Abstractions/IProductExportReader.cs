// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Streams the catalog for the CSV export.</summary>
public interface IProductExportReader
{
    /// <summary>Streams the catalog rows in SKU order.</summary>
    /// <param name="status">The status to keep, or null for every status.</param>
    /// <param name="categoryId">The category to keep, or null for every category.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    IAsyncEnumerable<ProductExportRow> StreamAsync(ItemStatus? status, Guid? categoryId, CancellationToken cancellationToken);
}
