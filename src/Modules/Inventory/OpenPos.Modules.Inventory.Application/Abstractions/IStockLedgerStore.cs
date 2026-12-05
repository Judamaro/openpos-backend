// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>
/// Persistence port of the stock ledger. Everything runs in the transaction of the shared <c>IDbSession</c>.
/// <see cref="LockLevelsAsync"/> is the only entry point to the stock rows: it holds their locks until the transaction ends.
/// </summary>
public interface IStockLedgerStore
{
    /// <summary>
    /// Creates the missing rows (<c>INSERT ... ON CONFLICT DO NOTHING</c>, ascending variant id) and loads the rows with
    /// <c>SELECT ... FOR UPDATE ORDER BY variant_id</c>, tracked for update. The result has one entry per requested variant.
    /// </summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantIds">The variants whose rows are locked.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The locked stock levels by variant id.</returns>
    Task<IReadOnlyDictionary<Guid, StockLevel>> LockLevelsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>The ACTIVE alerts of the variants in the branch (tracked).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantIds">The variants to look up.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active alerts by variant id.</returns>
    Task<IReadOnlyDictionary<Guid, StockAlert>> GetActiveAlertsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>Movements of a source (e.g. <c>SALE</c> and the sale id), oldest first, not tracked.</summary>
    /// <param name="sourceType">Kind of source document.</param>
    /// <param name="sourceId">Identifier of the source document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The movements of the source.</returns>
    Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(string sourceType, Guid sourceId, CancellationToken cancellationToken);

    /// <summary>The variants of the branch that already have any movement (INITIAL is only allowed for the others).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantIds">The variants to look up.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variants that have at least one movement.</returns>
    Task<IReadOnlySet<Guid>> VariantsWithMovementsAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>The stock a layaway sale holds (tracked, so the rows can be removed).</summary>
    /// <param name="saleId">The layaway sale.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reservations of the sale.</returns>
    Task<IReadOnlyList<StockReservation>> GetReservationsAsync(Guid saleId, CancellationToken cancellationToken);

    /// <summary>Tracks a new reservation.</summary>
    /// <param name="reservation">The reservation to insert.</param>
    void Add(StockReservation reservation);

    /// <summary>Tracks the removal of a reservation.</summary>
    /// <param name="reservation">The reservation to delete.</param>
    void Remove(StockReservation reservation);

    /// <summary>Tracks a new ledger entry.</summary>
    /// <param name="movement">The movement to insert.</param>
    void Add(StockMovement movement);

    /// <summary>Tracks a new alert.</summary>
    /// <param name="alert">The alert to insert.</param>
    void Add(StockAlert alert);

    /// <summary>Tracks a new discrepancy.</summary>
    /// <param name="discrepancy">The discrepancy to insert.</param>
    void Add(StockDiscrepancy discrepancy);

    /// <summary>Resolves the OPEN discrepancies of a sale that was voided; returns how many.</summary>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="resolvedBy">User recorded as resolver.</param>
    /// <param name="note">Resolution note.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of discrepancies resolved.</returns>
    Task<int> ResolveDiscrepanciesOfSaleAsync(Guid saleId, Guid? resolvedBy, string note, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Forgets every tracked change (a rejected posting must not leak into a later save of the same scope).</summary>
    void DiscardChanges();
}
