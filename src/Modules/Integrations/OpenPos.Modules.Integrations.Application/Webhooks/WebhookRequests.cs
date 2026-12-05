// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Webhooks;

/// <summary>POST /webhooks.</summary>
/// <param name="Url">URL events are posted to.</param>
/// <param name="Description">Description.</param>
/// <param name="EventTypes">Event types and patterns (1 to 100).</param>
public sealed record CreateWebhookCommand(string? Url, string? Description, IReadOnlyList<string>? EventTypes) : ICommand<WebhookWithSecretDto>;

/// <summary>PATCH /webhooks/{id}.</summary>
/// <param name="Id">The subscription.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Patch">The requested changes.</param>
public sealed record UpdateWebhookCommand(Guid Id, int ExpectedVersion, WebhookPatch Patch) : ICommand<WebhookDto>;

/// <summary>DELETE /webhooks/{id}: logical; cancels the pending deliveries.</summary>
/// <param name="Id">The subscription.</param>
public sealed record DeleteWebhookCommand(Guid Id) : ICommand;

/// <summary>POST /webhooks/{id}/rotate-secret.</summary>
/// <param name="Id">The subscription.</param>
public sealed record RotateWebhookSecretCommand(Guid Id) : ICommand<WebhookWithSecretDto>;

/// <summary>POST /webhooks/{id}/test: queues a synthetic <c>ping</c> for this subscription only.</summary>
/// <param name="Id">The subscription.</param>
public sealed record TestWebhookCommand(Guid Id) : ICommand<WebhookDeliveryDto>;

/// <summary>POST /webhook-deliveries/{id}/redeliver.</summary>
/// <param name="DeliveryId">The delivery to send again.</param>
public sealed record RedeliverCommand(Guid DeliveryId) : ICommand<WebhookDeliveryDto>;

/// <summary>GET /webhooks/{id}.</summary>
/// <param name="Id">The subscription.</param>
public sealed record GetWebhookQuery(Guid Id) : IQuery<WebhookDto>;

/// <summary>GET /webhooks.</summary>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value.</param>
public sealed record ListWebhooksQuery(string? Status, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<WebhookDto>>;

/// <summary>GET /webhooks/{id}/deliveries.</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="EventType">Optional event type filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value.</param>
public sealed record ListWebhookDeliveriesQuery(Guid WebhookId, string? Status, string? EventType, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<WebhookDeliveryDto>>;

/// <summary>GET /events/types.</summary>
public sealed record ListEventTypesQuery : IQuery<IReadOnlyList<EventTypeDto>>;
