// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Abstractions;

/// <summary>Unit of work of the Purchasing module: everything shares the transaction of the request.</summary>
public interface IPurchasingUnitOfWork
{
    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the tracked changes, e.g. after a rejected operation.</summary>
    void DiscardChanges();
}
