// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts.Events;

/// <summary>A customer was created. The payload carries no more personal data than the name: consumers read the rest through the API.</summary>
/// <param name="CustomerId">The customer id.</param>
/// <param name="Type">The customer type, upper case (<c>PERSON</c> or <c>COMPANY</c>).</param>
/// <param name="FullName">The full name.</param>
[IntegrationEventType("customer.created")]
public sealed record CustomerCreated(Guid CustomerId, string Type, string FullName) : IIntegrationEvent;

/// <summary>A customer was changed; <paramref name="ChangedFields"/> lists the fields that changed (no values: they are personal data).</summary>
/// <param name="CustomerId">The customer id.</param>
/// <param name="ChangedFields">The wire names of the fields that changed.</param>
[IntegrationEventType("customer.updated")]
public sealed record CustomerUpdated(Guid CustomerId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>The personal data of the customer was erased; the id (and the sales that point at it) remain.</summary>
/// <param name="CustomerId">The customer id.</param>
[IntegrationEventType("customer.anonymized")]
public sealed record CustomerAnonymized(Guid CustomerId) : IIntegrationEvent;
