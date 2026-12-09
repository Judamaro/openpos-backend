// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>Persistence port of the daily facts (implemented with Dapper in the Infrastructure project, inside the caller's transaction).</summary>
public interface IFactsStore
{
    /// <summary>
    /// Locks, until the end of the transaction, every business day of a range against the writers of those days: the facts of a day are written under a
    /// shared lock of the day (many projectors at once), and a rebuild reads the sales and replaces the stored rows under the exclusive one, so a late sale
    /// projected while a rebuild of its day runs waits for it instead of being deleted by it. Days are locked in ascending order, so two lockers cannot
    /// deadlock. A range of more than 62 days takes one lock on every day at once instead.
    /// </summary>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when every lock is held.</returns>
    Task LockRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the rows of a completed sale to the facts (upsert that adds to the existing figures), under the shared lock of its days, unless the sale already has its
    /// <see cref="FactProjectionKind.Completed"/> record: a repair that rebuilt it counted it already. The record is claimed under the same lock.
    /// </summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="facts">The rows.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the rows were written; false when the sale was already projected.</returns>
    Task<bool> AddSaleAsync(Guid saleId, FactSet facts, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the rows of a voided sale to the void tables (upsert that adds to the existing figures), unless the sale already has its <see cref="FactProjectionKind.Voided"/> record.
    /// </summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="sales">The sales void rows.</param>
    /// <param name="payments">The payments void rows.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the rows were written; false when the void was already projected.</returns>
    Task<bool> AddVoidAsync(Guid saleId, IReadOnlyList<SalesVoidFact> sales, IReadOnlyList<PaymentVoidFact> payments, CancellationToken cancellationToken);

    /// <summary>Reads what is stored for a range of days: facts of those days and void rows whose sale day or void day falls in it.</summary>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored rows.</returns>
    Task<FactSnapshot> LoadAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces what is stored for a range of days (same selection as <see cref="LoadAsync"/>) with the given rows, and records every sale and void the rows were
    /// computed from, so the consumers of events that were not delivered yet skip them.
    /// </summary>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="snapshot">The rows to store.</param>
    /// <param name="projections">The sales and voids the rows account for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the range holds the new rows.</returns>
    Task ReplaceAsync(DateOnly from, DateOnly to, FactSnapshot snapshot, IReadOnlyList<FactProjection> projections, CancellationToken cancellationToken);
}
