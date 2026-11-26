// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Domain;

public interface IDomainEvent
{
    Guid Id { get; }

    DateTimeOffset OccurredAt { get; }
}
