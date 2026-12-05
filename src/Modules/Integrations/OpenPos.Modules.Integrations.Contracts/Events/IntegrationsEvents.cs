// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Contracts.Events;

/// <summary>A webhook subscription was created.</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="Url">Its URL.</param>
/// <param name="EventTypes">The event types and patterns it receives.</param>
[IntegrationEventType("webhook.created")]
public sealed record WebhookCreated(Guid WebhookId, string Url, IReadOnlyList<string> EventTypes) : IIntegrationEvent;

/// <summary>A webhook subscription was changed; <paramref name="ChangedFields"/> lists the wire names of the fields that changed (<c>status</c> among them for a switch on or off).</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="ChangedFields">The fields that changed.</param>
[IntegrationEventType("webhook.updated")]
public sealed record WebhookUpdated(Guid WebhookId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>A webhook subscription was deleted.</summary>
/// <param name="WebhookId">The subscription.</param>
[IntegrationEventType("webhook.deleted")]
public sealed record WebhookDeleted(Guid WebhookId) : IIntegrationEvent;

/// <summary>A webhook subscription was suspended after too many consecutive failed deliveries.</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="Url">Its URL.</param>
/// <param name="ConsecutiveFailures">The failures in a row that suspended it.</param>
/// <param name="LastError">The last error, if any.</param>
[IntegrationEventType("webhook.suspended")]
public sealed record WebhookSuspended(Guid WebhookId, string Url, int ConsecutiveFailures, string? LastError) : IIntegrationEvent;
