// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the module: flushes tracked aggregates inside the request transaction.</summary>
public interface IOrganizationUnitOfWork
{
    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Sets the version the client claims to have seen (<c>If-Match</c>); a concurrent change then fails the save with VERSION_MISMATCH.</summary>
    /// <typeparam name="TEntity">The versioned entity type.</typeparam>
    /// <param name="entity">The tracked entity.</param>
    /// <param name="expectedVersion">The version that the client last saw.</param>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned;

    /// <summary>Takes a transaction-scoped advisory lock that serializes concurrent setup attempts.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task LockSetupAsync(CancellationToken cancellationToken);
}
