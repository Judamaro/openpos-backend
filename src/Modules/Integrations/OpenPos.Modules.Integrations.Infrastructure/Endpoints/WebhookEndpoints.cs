// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the webhooks, their deliveries and the event catalog (API-02).</summary>
internal static class WebhookEndpoints
{
    /// <summary>Maps the <c>/webhooks</c>, <c>/webhook-deliveries</c> and <c>/events/types</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapWebhookEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var webhooks = endpoints.MapGroup("/webhooks").WithTags("Webhooks");

        webhooks.MapPost("/", async (CreateWebhookRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateWebhookCommand(body.Url, body.Description, body.EventTypes), ct))
                    .ToCreatedResult(webhook => $"/api/v1/webhooks/{webhook.Id}"))
            .WithSummary("Creates a webhook; the response carries the signing secret, shown only once (WEBHOOK_URL_INVALID, UNKNOWN_EVENT_TYPE, SECRETS_KEY_NOT_CONFIGURED)")
            .WithErrorCodes(ErrorCodes.WebhookUrlInvalid, ErrorCodes.UnknownEventType, ErrorCodes.SecretsKeyNotConfigured)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapGet("/", async (
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListWebhooksQuery(status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("The webhooks (never their secrets); status=ACTIVE|DISABLED|SUSPENDED")
            .WithSort(WebhookQueries.WebhookSort.Description)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetWebhookQuery(id), ct)).ToHttpResult())
            .WithSummary("A webhook (without its secret)")
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapPatch("/{id:guid}", async (Guid id, UpdateWebhookRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateWebhookCommand(id, version.Value, new WebhookPatch(body.Url, body.Description, body.EventTypes, body.Status)), ct)).ToHttpResult())
            .WithSummary("Updates a webhook (a field that is not sent stays); status=DISABLED cancels the pending deliveries, status=ACTIVE reactivates a suspended webhook; requires If-Match")
            .WithErrorCodes(ErrorCodes.WebhookUrlInvalid, ErrorCodes.UnknownEventType, ErrorCodes.PluginOwned)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage)
            .WithIfMatch();

        webhooks.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteWebhookCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a webhook (logically) and cancels its pending deliveries")
            .WithErrorCodes(ErrorCodes.PluginOwned)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapPost("/{id:guid}/rotate-secret", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RotateWebhookSecretCommand(id), ct)).ToHttpResult())
            .WithSummary("Generates a new signing secret, returned once; the previous one keeps signing for 24 hours (requests carry both signatures)")
            .WithErrorCodes(ErrorCodes.SecretsKeyNotConfigured, ErrorCodes.PluginOwned)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapPost("/{id:guid}/test", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TestWebhookCommand(id), ct))
                    .ToHttpResult(delivery => Results.Accepted($"/api/v1/webhooks/{id}/deliveries", delivery)))
            .WithSummary("Queues a synthetic ping event for this webhook only and returns the delivery (202); WEBHOOK_NOT_ACTIVE when it is disabled or suspended")
            .WithErrorCodes(ErrorCodes.WebhookNotActive)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        webhooks.MapGet("/{id:guid}/deliveries", async (
                    Guid id,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "event_type")] string? eventType,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListWebhookDeliveriesQuery(id, status, eventType, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("The deliveries of a webhook with their attempts, most recent first; status=PENDING|RETRYING|SUCCEEDED|DEAD|CANCELLED, event_type=<exact type>")
            .WithSort(WebhookQueries.DeliverySort.Description)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        endpoints.MapPost("/webhook-deliveries/{id:guid}/redeliver", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RedeliverCommand(id), ct))
                    .ToHttpResult(delivery => Results.Accepted($"/api/v1/webhooks/{delivery.WebhookId}/deliveries", delivery)))
            .WithTags("Webhooks")
            .WithSummary("Queues a new delivery of the same event (same X-POS-Event-Id) for a DEAD or SUCCEEDED delivery (202); DELIVERY_IN_PROGRESS when another is pending")
            .WithErrorCodes(ErrorCodes.DeliveryInProgress, ErrorCodes.WebhookNotActive)
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);

        endpoints.MapGet("/events/types", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListEventTypesQuery(), ct)).ToHttpResult(types => Results.Ok(new { data = types })))
            .WithTags("Webhooks")
            .WithSummary("The catalog of event types webhooks can subscribe to (with their schema version), plus the synthetic ping")
            .RequirePermission(PermissionCodes.IntegrationsWebhooksManage);
    }
}
