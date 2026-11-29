// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port: flushes tracked aggregates inside the request transaction.</summary>
public interface ICatalogUnitOfWork
{
    /// <summary>Flushes the tracked changes.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Records the version the client saw (<c>If-Match</c>); a stale value fails the save with VERSION_MISMATCH.</summary>
    /// <typeparam name="TEntity">The type of the versioned entity.</typeparam>
    /// <param name="entity">The entity.</param>
    /// <param name="expectedVersion">The version the client saw.</param>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned;

    /// <summary>Marks an aggregate as modified although only its children changed, so its version (ETag) moves.</summary>
    /// <typeparam name="TEntity">The type of the entity.</typeparam>
    /// <param name="entity">The entity.</param>
    void Touch<TEntity>(TEntity entity)
        where TEntity : class;

    /// <summary>Drops tracked entities (between import batches).</summary>
    void ClearTracking();
}
