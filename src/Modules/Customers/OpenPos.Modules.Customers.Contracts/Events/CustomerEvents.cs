// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;

namespace OpenPos.Modules.Customers.Contracts.Events;

/// <summary>A customer was created. The payload carries no more personal data than the name: consumers read the rest through the API.</summary>
[IntegrationEventType("customer.created")]
public sealed record CustomerCreated(Guid CustomerId, string Type, string FullName) : IIntegrationEvent;

/// <summary><paramref name="ChangedFields"/> lists the fields that changed (no values: they are personal data).</summary>
[IntegrationEventType("customer.updated")]
public sealed record CustomerUpdated(Guid CustomerId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>The personal data of the customer was erased; the id (and the sales that point at it) remain.</summary>
[IntegrationEventType("customer.anonymized")]
public sealed record CustomerAnonymized(Guid CustomerId) : IIntegrationEvent;
