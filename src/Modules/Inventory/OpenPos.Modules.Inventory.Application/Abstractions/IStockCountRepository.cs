// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the physical count aggregate.</summary>
public interface IStockCountRepository
{
    /// <summary>Tracks a new count.</summary>
    /// <param name="count">The count to insert.</param>
    void Add(StockCount count);

    /// <summary>
    /// Takes <c>SELECT ... FOR UPDATE</c> on the count row, then loads the count with its lines (tracked). Counting, submitting, posting and cancelling
    /// therefore queue up on the count: a line is never recorded into a count that another request is closing.
    /// </summary>
    /// <param name="id">Identifier of the count.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count, or null when it does not exist.</returns>
    Task<StockCount?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether the branch has a count that is OPEN or SUBMITTED.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when a count is in progress.</returns>
    Task<bool> HasCountInProgressAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>Next consecutive number of the branch (row-locked counter, gap-free because it shares the transaction).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next count number.</returns>
    Task<long> NextNumberAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>Ids of the variants that have a stock level in the branch (the scope of a FULL count).</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variant ids.</returns>
    Task<IReadOnlyList<Guid>> VariantIdsWithStockAsync(Guid branchId, CancellationToken cancellationToken);
}
