// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Persistence port of the supplier products (the variants each supplier sells).</summary>
public interface ISupplierProductRepository
{
    /// <summary>Tracks a new relation.</summary>
    /// <param name="product">The relation to insert.</param>
    void Add(SupplierProduct product);

    /// <summary>Tracks a relation for deletion.</summary>
    /// <param name="product">The relation to delete.</param>
    void Remove(SupplierProduct product);

    /// <summary>
    /// Takes a transaction-scoped advisory lock per variant (in ascending order), so the single-preferred-supplier rule and the creation of a relation by a
    /// receipt cannot race.
    /// </summary>
    /// <param name="variantIds">The variants about to be written.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when every lock is held.</returns>
    Task LockVariantsAsync(IEnumerable<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>Every relation of a supplier (tracked).</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The relations.</returns>
    Task<IReadOnlyList<SupplierProduct>> ListOfSupplierAsync(Guid supplierId, CancellationToken cancellationToken);

    /// <summary>The relations of some variants across every supplier (tracked); used to demote the previous preferred supplier.</summary>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The relations.</returns>
    Task<IReadOnlyList<SupplierProduct>> ListOfVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>The relations of a supplier for some variants (tracked).</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The relations found.</returns>
    Task<IReadOnlyList<SupplierProduct>> FindAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>The last cost the supplier charged for each variant (variants without one are absent).</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The last cost per variant.</returns>
    Task<IReadOnlyDictionary<Guid, decimal>> GetLastCostsAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);
}
