// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>
/// Row keyed by a natural or composite key (catalogs, join tables, singletons) that still carries the standard audit columns and the
/// optimistic-concurrency <see cref="Version"/>. Stamped by the persistence layer.
/// </summary>
public abstract class AuditedRow : IAuditable, IVersioned
{
    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; protected set; }

    /// <inheritdoc />
    public DateTimeOffset UpdatedAt { get; protected set; }

    /// <inheritdoc />
    public Guid? CreatedBy { get; protected set; }

    /// <inheritdoc />
    public int Version { get; protected set; }

    /// <inheritdoc />
    void IAuditable.StampCreated(DateTimeOffset now, Guid? actorId)
    {
        CreatedAt = now;
        UpdatedAt = now;
        CreatedBy = actorId;
    }

    /// <inheritdoc />
    void IAuditable.StampUpdated(DateTimeOffset now) => UpdatedAt = now;
}
