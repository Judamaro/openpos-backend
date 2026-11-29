// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>Unit of work of the Customers module.</summary>
public interface ICustomersUnitOfWork
{
    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Makes the next save fail with a concurrency conflict when the stored version differs.</summary>
    /// <typeparam name="TEntity">The versioned entity type.</typeparam>
    /// <param name="entity">The tracked entity.</param>
    /// <param name="expectedVersion">The version the client read.</param>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, OpenPos.SharedKernel.Domain.IVersioned;

    /// <summary>Forgets the tracked changes, e.g. after a rejected update.</summary>
    void DiscardChanges();
}
