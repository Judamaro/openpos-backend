// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Base record for in-process domain events raised by aggregates.</summary>
public abstract record DomainEvent : IDomainEvent
{
    /// <summary>Initializes a new instance with a fresh time-ordered identifier, occurring now (UTC).</summary>
    protected DomainEvent()
        : this(Guid.CreateVersion7(), DateTimeOffset.UtcNow)
    {
    }

    /// <summary>Initializes a new instance with an explicit identifier and timestamp.</summary>
    /// <param name="id">Unique identifier of the event.</param>
    /// <param name="occurredAt">Instant at which the event happened.</param>
    protected DomainEvent(Guid id, DateTimeOffset occurredAt)
    {
        Id = id;
        OccurredAt = occurredAt;
    }

    /// <inheritdoc />
    public Guid Id { get; }

    /// <inheritdoc />
    public DateTimeOffset OccurredAt { get; }
}
