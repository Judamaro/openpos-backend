// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>
/// Public API of the Catalog module for Inventory, Sales and Reporting. Implemented over the caller's transaction
/// (<c>IDbSession</c>), so it can be used inside another module's unit of work.
/// </summary>
public interface ICatalogReader
{
    /// <summary>Gets a variant, including archived and soft-deleted ones (flags tell).</summary>
    /// <param name="variantId">The variant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variant, or null when the id never existed.</returns>
    Task<SellableVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken = default);

    /// <summary>Batch version of <see cref="GetVariantAsync"/>; unknown ids are simply absent from the result.</summary>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variants indexed by id.</returns>
    Task<IReadOnlyDictionary<Guid, SellableVariant>> GetVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default);

    /// <summary>Finds variants by SKU (case-insensitive). Archived variants are included, soft-deleted ones are flagged; unknown SKUs are absent.</summary>
    /// <param name="skus">The SKUs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variants indexed by lower-cased SKU.</returns>
    Task<IReadOnlyDictionary<string, SellableVariant>> FindBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken = default);

    /// <summary>Ids of the non-deleted variants whose SKU or display name contains <paramref name="text"/> (accent- and case-insensitive), at most <paramref name="limit"/>.</summary>
    /// <param name="text">The text to look for.</param>
    /// <param name="limit">The maximum number of ids.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching variant ids.</returns>
    Task<IReadOnlyList<Guid>> SearchVariantIdsAsync(string text, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a scanned or typed code: barcode, then SKU (case-insensitive), then scale barcode. Only active variants of active products.
    /// An ambiguous code is reported through <see cref="CodeLookupOutcome.CodeAmbiguous"/>.
    /// </summary>
    /// <param name="code">The scanned or typed code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome; its match is null when nothing matches.</returns>
    Task<CodeLookupOutcome> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>The names of categories (reports show them next to the id); unknown ids are absent.</summary>
    /// <param name="categoryIds">The categories.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names indexed by id.</returns>
    Task<IReadOnlyDictionary<Guid, string>> GetCategoryNamesAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken = default);

    /// <summary>The active modifier groups assigned to a product with their active options, in presentation order (CAT-05).</summary>
    /// <param name="productId">The product.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups; empty when the product has none.</returns>
    Task<IReadOnlyList<ModifierGroupInfo>> GetProductModifierGroupsAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>Modifier options by id, archived ones included (their <c>IsActive</c> tells); unknown ids are absent.</summary>
    /// <param name="optionIds">The options.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The options indexed by id.</returns>
    Task<IReadOnlyDictionary<Guid, ModifierOptionInfo>> GetModifierOptionsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken = default);
}
