// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Entities carrying the audit columns of spec 0.2 (created_at, updated_at, created_by). Stamped by the persistence layer.</summary>
public interface IAuditable
{
    /// <summary>Gets the instant at which the entity was created.</summary>
    DateTimeOffset CreatedAt { get; }

    /// <summary>Gets the instant of the last update.</summary>
    DateTimeOffset UpdatedAt { get; }

    /// <summary>Gets the identifier of the actor that created the entity, or null for system-created rows.</summary>
    Guid? CreatedBy { get; }

    /// <summary>Stamps the creation audit columns.</summary>
    /// <param name="now">Creation instant, also used as the first update instant.</param>
    /// <param name="actorId">Actor creating the entity, or null when there is none.</param>
    void StampCreated(DateTimeOffset now, Guid? actorId);

    /// <summary>Stamps the update audit column.</summary>
    /// <param name="now">Update instant.</param>
    void StampUpdated(DateTimeOffset now);
}
