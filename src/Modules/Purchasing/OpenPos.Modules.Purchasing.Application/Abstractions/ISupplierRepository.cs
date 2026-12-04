// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Persistence port of the supplier aggregate.</summary>
public interface ISupplierRepository
{
    /// <summary>Tracks a new supplier.</summary>
    /// <param name="supplier">The supplier to insert.</param>
    void Add(Supplier supplier);

    /// <summary>Tracks a supplier for deletion.</summary>
    /// <param name="supplier">The supplier to delete.</param>
    void Remove(Supplier supplier);

    /// <summary>Loads a supplier without locking it.</summary>
    /// <param name="id">Identifier of the supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supplier, or null when it does not exist.</returns>
    Task<Supplier?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Takes <c>SELECT ... FOR UPDATE</c> on the supplier row and loads it (tracked), so edits, deactivation and deletion queue up.</summary>
    /// <param name="id">Identifier of the supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supplier, or null when it does not exist.</returns>
    Task<Supplier?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Takes <c>FOR SHARE</c> on the supplier row and loads it (not tracked): a document that relies on the supplier being active cannot race with its
    /// deactivation or deletion.
    /// </summary>
    /// <param name="id">Identifier of the supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supplier, or null when it does not exist.</returns>
    Task<Supplier?> GetSharedAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether the supplier has purchase orders or goods receipts.</summary>
    /// <param name="id">Identifier of the supplier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the supplier is referenced by a document.</returns>
    Task<bool> HasDocumentsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The supplier that already uses a tax id or code, other than <paramref name="exceptId"/>.</summary>
    /// <param name="taxIdNormalized">The normalized tax id, or null.</param>
    /// <param name="code">The code, or null.</param>
    /// <param name="exceptId">Supplier to ignore (the one being edited).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The duplicated field (<c>tax_id</c> or <c>code</c>), or null when both are free.</returns>
    Task<string?> FindDuplicateFieldAsync(string? taxIdNormalized, string? code, Guid? exceptId, CancellationToken cancellationToken);
}
