// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Domain;

/// <summary>Entities carrying the audit columns of spec 0.2 (created_at, updated_at, created_by). Stamped by the persistence layer.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    DateTimeOffset UpdatedAt { get; }

    Guid? CreatedBy { get; }

    void StampCreated(DateTimeOffset now, Guid? actorId);

    void StampUpdated(DateTimeOffset now);
}
