// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Reads for the import planner (Dapper in Infrastructure).</summary>
public interface IProductImportLookups
{
    /// <summary>Gets the variants of the given SKUs.</summary>
    /// <param name="skus">The SKUs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variants indexed by lower-cased SKU.</returns>
    Task<IReadOnlyDictionary<string, ExistingVariant>> GetBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken);

    /// <summary>Gets the owners of the given barcodes.</summary>
    /// <param name="codes">The barcodes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The owners of the barcodes that are in use.</returns>
    Task<IReadOnlyList<BarcodeOwner>> GetBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    /// <summary>Gets the active tax profiles by name.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile ids indexed by name.</returns>
    Task<IReadOnlyDictionary<string, Guid>> GetTaxProfileIdsByNameAsync(CancellationToken cancellationToken);

    /// <summary>Gets every category.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    Task<IReadOnlyList<CategoryRef>> GetCategoriesAsync(CancellationToken cancellationToken);
}
