// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Webhooks;

/// <summary>Handlers of the webhook requests (API-02): list, read, create, update, delete, rotate the secret, test and redeliver.</summary>
/// <param name="webhooks">Subscription repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="deliveries">Write side of the deliveries.</param>
/// <param name="catalog">The event catalog.</param>
/// <param name="urlValidator">Checks the URLs.</param>
/// <param name="protector">Encrypts the secrets.</param>
/// <param name="events">Outbox publisher.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
/// <param name="actor">The current actor.</param>
internal sealed class WebhookHandlers(
    IWebhookRepository webhooks,
    IWebhookQueries queries,
    IWebhookDeliveryStore deliveries,
    IIntegrationEventCatalog catalog,
    IWebhookUrlValidator urlValidator,
    ISecretProtector protector,
    IEventBus events,
    IAuditLog audit,
    IClock clock,
    ICurrentActor actor) :
    IQueryHandler<GetWebhookQuery, WebhookDto>,
    IQueryHandler<ListWebhooksQuery, CursorPage<WebhookDto>>,
    IQueryHandler<ListWebhookDeliveriesQuery, CursorPage<WebhookDeliveryDto>>,
    IQueryHandler<ListEventTypesQuery, IReadOnlyList<EventTypeDto>>,
    ICommandHandler<CreateWebhookCommand, WebhookWithSecretDto>,
    ICommandHandler<UpdateWebhookCommand, WebhookDto>,
    ICommandHandler<DeleteWebhookCommand, Unit>,
    ICommandHandler<RotateWebhookSecretCommand, WebhookWithSecretDto>,
    ICommandHandler<TestWebhookCommand, WebhookDeliveryDto>,
    ICommandHandler<RedeliverCommand, WebhookDeliveryDto>
{
    private static readonly string[] DeliveryStatuses = ["PENDING", "RETRYING", "SUCCEEDED", "DEAD", "CANCELLED"];

    /// <inheritdoc />
    public async Task<Result<WebhookDto>> Handle(GetWebhookQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } dto ? dto : WebhookErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<WebhookDto>>> Handle(ListWebhooksQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.Trim().ToUpperInvariant();
            if (status is not ("ACTIVE" or "DISABLED" or "SUSPENDED"))
            {
                return Error.Validation("status", "must be ACTIVE, DISABLED or SUSPENDED", "invalid");
            }
        }

        return await queries.ListAsync(status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<WebhookDeliveryDto>>> Handle(ListWebhookDeliveriesQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.Trim().ToUpperInvariant();
            if (!DeliveryStatuses.Contains(status))
            {
                return Error.Validation("status", $"must be one of {string.Join(", ", DeliveryStatuses)}", "invalid");
            }
        }

        if (await queries.GetAsync(query.WebhookId, cancellationToken) is null)
        {
            return WebhookErrors.NotFound();
        }

        var eventType = string.IsNullOrWhiteSpace(query.EventType) ? null : query.EventType.Trim();
        return await queries.ListDeliveriesAsync(query.WebhookId, status, eventType, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<EventTypeDto>>> Handle(ListEventTypesQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<EventTypeDto> types =
        [
            .. catalog.Types
                .Select(descriptor => new EventTypeDto(descriptor.Type, descriptor.SchemaVersion))
                .Append(new EventTypeDto(WebhookLimits.PingType, 1))
                .OrderBy(descriptor => descriptor.Type, StringComparer.Ordinal),
        ];
        return Task.FromResult<Result<IReadOnlyList<EventTypeDto>>>(Result<IReadOnlyList<EventTypeDto>>.Success(types));
    }

    /// <inheritdoc />
    public async Task<Result<WebhookWithSecretDto>> Handle(CreateWebhookCommand command, CancellationToken cancellationToken)
    {
        if (!protector.IsConfigured)
        {
            return WebhookErrors.SecretsKeyNotConfigured();
        }

        var secret = WebhookSigner.GenerateSecret();
        var created = WebhookSubscription.Create(Guid.CreateVersion7(), command.Url ?? string.Empty, command.Description, command.EventTypes, protector.Protect(secret));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var subscription = created.Value;
        var valid = await ValidateAsync(subscription.Url, subscription.EventTypes, cancellationToken);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (await webhooks.CountAsync(cancellationToken) >= WebhookLimits.MaxSubscriptions)
        {
            return WebhookErrors.LimitReached();
        }

        webhooks.Add(subscription);
        await webhooks.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new WebhookCreated(subscription.Id, subscription.Url, subscription.EventTypes), cancellationToken: cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("integrations.webhook.created", "webhook", subscription.Id.ToString(), After: new { url = subscription.Url, event_types = subscription.EventTypes }),
            cancellationToken);
        return WebhookWithSecretDto.From((await queries.GetAsync(subscription.Id, cancellationToken))!, secret);
    }

    /// <inheritdoc />
    public async Task<Result<WebhookDto>> Handle(UpdateWebhookCommand command, CancellationToken cancellationToken)
    {
        var subscription = await webhooks.GetForUpdateAsync(command.Id, cancellationToken);
        if (subscription is null)
        {
            return WebhookErrors.NotFound();
        }

        if (subscription.OwnerPluginId is { } owner)
        {
            return PluginErrors.Owned(owner);
        }

        var version = subscription.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var previousStatus = subscription.Status;
        var patch = command.Patch;
        var newUrl = patch.Url?.Trim();
        var newTypes = WebhookSubscription.NormalizeEventTypes(patch.EventTypes);
        var valid = await ValidateAsync(
            newUrl is not null && newUrl != subscription.Url ? newUrl : null,
            newTypes is not null && !newTypes.SequenceEqual(subscription.EventTypes, StringComparer.Ordinal) ? newTypes : null,
            cancellationToken);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var updated = subscription.Update(patch, out var changed);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (changed.Count == 0)
        {
            return (await queries.GetAsync(subscription.Id, cancellationToken))!;
        }

        await webhooks.SaveChangesAsync(cancellationToken);
        if (subscription.Status == WebhookStatus.Disabled && previousStatus != WebhookStatus.Disabled)
        {
            await deliveries.CancelPendingAsync(subscription.Id, clock.UtcNow, cancellationToken);
        }

        await events.PublishAsync(new WebhookUpdated(subscription.Id, changed), cancellationToken: cancellationToken);
        var action = previousStatus == WebhookStatus.Suspended && subscription.Status == WebhookStatus.Active ? "integrations.webhook.reactivated" : "integrations.webhook.updated";
        await audit.RecordAsync(new AuditEntry(action, "webhook", subscription.Id.ToString(), After: new { changed_fields = changed }), cancellationToken);
        return (await queries.GetAsync(subscription.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(DeleteWebhookCommand command, CancellationToken cancellationToken)
    {
        var subscription = await webhooks.GetForUpdateAsync(command.Id, cancellationToken);
        if (subscription is null)
        {
            return WebhookErrors.NotFound();
        }

        if (subscription.OwnerPluginId is { } owner)
        {
            return PluginErrors.Owned(owner);
        }

        subscription.Delete(clock.UtcNow);
        await webhooks.SaveChangesAsync(cancellationToken);
        await deliveries.CancelPendingAsync(subscription.Id, clock.UtcNow, cancellationToken);
        await events.PublishAsync(new WebhookDeleted(subscription.Id), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.webhook.deleted", "webhook", subscription.Id.ToString(), Before: new { url = subscription.Url }), cancellationToken);
        return Unit.Value;
    }

    /// <inheritdoc />
    public async Task<Result<WebhookWithSecretDto>> Handle(RotateWebhookSecretCommand command, CancellationToken cancellationToken)
    {
        if (!protector.IsConfigured)
        {
            return WebhookErrors.SecretsKeyNotConfigured();
        }

        var subscription = await webhooks.GetForUpdateAsync(command.Id, cancellationToken);
        if (subscription is null)
        {
            return WebhookErrors.NotFound();
        }

        if (subscription.OwnerPluginId is { } owner)
        {
            return PluginErrors.Owned(owner);
        }

        var secret = WebhookSigner.GenerateSecret();
        subscription.RotateSecret(protector.Protect(secret), clock.UtcNow);
        await webhooks.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new WebhookUpdated(subscription.Id, ["secret"]), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.webhook.secret_rotated", "webhook", subscription.Id.ToString()), cancellationToken);
        return WebhookWithSecretDto.From((await queries.GetAsync(subscription.Id, cancellationToken))!, secret);
    }

    /// <inheritdoc />
    public async Task<Result<WebhookDeliveryDto>> Handle(TestWebhookCommand command, CancellationToken cancellationToken)
    {
        var subscription = await webhooks.GetAsync(command.Id, cancellationToken);
        if (subscription is null)
        {
            return WebhookErrors.NotFound();
        }

        if (subscription.Status != WebhookStatus.Active)
        {
            return WebhookErrors.NotActive();
        }

        var now = clock.UtcNow;
        var eventId = Guid.CreateVersion7();
        var delivery = new NewDelivery(
            Guid.CreateVersion7(),
            subscription.Id,
            eventId,
            WebhookLimits.PingType,
            eventId.ToString(),
            now,
            actor.BranchId,
            actor.UserId,
            1,
            JsonSerializer.Serialize(new { webhook_id = subscription.Id }),
            now);
        await deliveries.TryEnqueueAsync(delivery, cancellationToken);
        return (await queries.GetDeliveryAsync(delivery.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<WebhookDeliveryDto>> Handle(RedeliverCommand command, CancellationToken cancellationToken)
    {
        var source = await deliveries.FindAsync(command.DeliveryId, cancellationToken);
        if (source is null)
        {
            return WebhookErrors.DeliveryNotFound();
        }

        var subscription = await webhooks.GetForUpdateAsync(source.SubscriptionId, cancellationToken);
        if (subscription is null)
        {
            return WebhookErrors.NotFound();
        }

        if (source.Status is DeliveryStatus.Pending or DeliveryStatus.Retrying)
        {
            return WebhookErrors.DeliveryInProgress();
        }

        if (source.Status != DeliveryStatus.Dead && source.Status != DeliveryStatus.Succeeded)
        {
            return WebhookErrors.NotRedeliverable();
        }

        if (subscription.Status != WebhookStatus.Active)
        {
            return WebhookErrors.NotActive();
        }

        var now = clock.UtcNow;
        var delivery = new NewDelivery(
            Guid.CreateVersion7(),
            source.SubscriptionId,
            source.EventId,
            source.EventType,
            source.EntityKey,
            source.OccurredAt,
            source.BranchId,
            source.ActorId,
            source.SchemaVersion,
            source.Payload,
            now);
        if (!await deliveries.TryEnqueueAsync(delivery, cancellationToken))
        {
            return WebhookErrors.DeliveryInProgress();
        }

        await audit.RecordAsync(
            new AuditEntry("integrations.webhook.redelivered", "webhook", subscription.Id.ToString(), After: new { event_id = source.EventId, from_delivery_id = source.Id }),
            cancellationToken);
        return (await queries.GetDeliveryAsync(delivery.Id, cancellationToken))!;
    }

    private async Task<Result> ValidateAsync(string? url, IReadOnlyList<string>? eventTypes, CancellationToken cancellationToken)
    {
        if (url is not null)
        {
            var checkedUrl = await urlValidator.ValidateAsync(url, cancellationToken);
            if (checkedUrl.IsFailure)
            {
                return checkedUrl;
            }
        }

        foreach (var type in eventTypes ?? [])
        {
            if (!IsKnown(type))
            {
                return WebhookErrors.UnknownEventType(type);
            }
        }

        return Result.Success();
    }

    private bool IsKnown(string type) => EventTypeCatalogRules.IsKnown(catalog, type);
}
