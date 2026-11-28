// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>In-process event raised by an aggregate when something relevant happens in the domain.</summary>
public interface IDomainEvent
{
    /// <summary>Gets the unique identifier of the event.</summary>
    Guid Id { get; }

    /// <summary>Gets the instant at which the event happened.</summary>
    DateTimeOffset OccurredAt { get; }
}
