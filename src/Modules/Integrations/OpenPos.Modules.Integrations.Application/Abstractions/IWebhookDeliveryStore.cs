// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>A delivery to queue.</summary>
/// <param name="Id">Identifier of the delivery.</param>
/// <param name="SubscriptionId">The subscription it goes to.</param>
/// <param name="EventId">The event (the <c>X-POS-Event-Id</c>).</param>
/// <param name="EventType">Wire name of the event.</param>
/// <param name="EntityKey">Key that orders the deliveries of the subscription.</param>
/// <param name="OccurredAt">Instant of the event.</param>
/// <param name="BranchId">Branch of the event, if any.</param>
/// <param name="ActorId">Actor of the event, if any.</param>
/// <param name="SchemaVersion">Schema version of the payload.</param>
/// <param name="Payload">JSON payload.</param>
/// <param name="Now">The current instant: creation and first attempt.</param>
public sealed record NewDelivery(
    Guid Id,
    Guid SubscriptionId,
    Guid EventId,
    string EventType,
    string EntityKey,
    DateTimeOffset OccurredAt,
    Guid? BranchId,
    Guid? ActorId,
    int SchemaVersion,
    string Payload,
    DateTimeOffset Now);

/// <summary>An existing delivery, the source of a redelivery.</summary>
/// <param name="Id">Identifier of the delivery.</param>
/// <param name="SubscriptionId">The subscription it went to.</param>
/// <param name="EventId">The event.</param>
/// <param name="EventType">Wire name of the event.</param>
/// <param name="EntityKey">Key that orders the deliveries of the subscription.</param>
/// <param name="OccurredAt">Instant of the event.</param>
/// <param name="BranchId">Branch of the event, if any.</param>
/// <param name="ActorId">Actor of the event, if any.</param>
/// <param name="SchemaVersion">Schema version of the payload.</param>
/// <param name="Payload">JSON payload.</param>
/// <param name="Status">Status of the delivery.</param>
public sealed record DeliverySource(
    Guid Id,
    Guid SubscriptionId,
    Guid EventId,
    string EventType,
    string EntityKey,
    DateTimeOffset OccurredAt,
    Guid? BranchId,
    Guid? ActorId,
    int SchemaVersion,
    string Payload,
    DeliveryStatus Status);

/// <summary>Write side of the deliveries used by the API handlers (the worker has its own SQL).</summary>
public interface IWebhookDeliveryStore
{
    /// <summary>Finds a delivery.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The delivery, or null.</returns>
    Task<DeliverySource?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Queues a delivery, unless an unfinished delivery of the same event to the same subscription exists.</summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when it was queued; false when another delivery of that event is still pending.</returns>
    Task<bool> TryEnqueueAsync(NewDelivery delivery, CancellationToken cancellationToken);

    /// <summary>Cancels the unfinished deliveries of a subscription. The caller updates the subscription row first, in the same transaction, so a fan-out holding the row has committed its deliveries before this runs.</summary>
    /// <param name="subscriptionId">The subscription.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many deliveries were cancelled.</returns>
    Task<int> CancelPendingAsync(Guid subscriptionId, DateTimeOffset now, CancellationToken cancellationToken);
}
