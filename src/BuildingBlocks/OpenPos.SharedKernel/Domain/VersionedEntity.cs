// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Entity of an aggregate (not a root) that carries the audit columns and its own optimistic-concurrency <see cref="Version"/>.</summary>
/// <typeparam name="TId">Type of the entity identifier.</typeparam>
public abstract class VersionedEntity<TId> : Entity<TId>, IVersioned
    where TId : notnull
{
    /// <inheritdoc />
    public int Version { get; protected set; }
}
