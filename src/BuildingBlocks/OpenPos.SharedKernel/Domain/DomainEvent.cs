// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Domain;

/// <summary>Base record for in-process domain events raised by aggregates.</summary>
public abstract record DomainEvent : IDomainEvent
{
    protected DomainEvent()
        : this(Guid.CreateVersion7(), DateTimeOffset.UtcNow)
    {
    }

    protected DomainEvent(Guid id, DateTimeOffset occurredAt)
    {
        Id = id;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; }

    public DateTimeOffset OccurredAt { get; }
}
