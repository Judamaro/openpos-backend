// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>
/// The fan-out of the outbox: for every dispatched event it queues a delivery for each ACTIVE or SUSPENDED subscription whose patterns match (a
/// suspended one keeps its queue, which waits until it is reactivated: API-02 RN-6), never the notice of its own suspension. It runs inside the
/// transaction that marks the event dispatched, so a failure retries the event, and the unique index on open deliveries makes the retry idempotent.
/// </summary>
/// <param name="session">The shared database session.</param>
/// <param name="clock">The clock.</param>
internal sealed class WebhookFanOutObserver(IDbSession session, IClock clock) : IOutboxEventObserver
{
    /// <summary>
    /// Selects the subscriptions that receive events and locks them <c>FOR SHARE</c>. A concurrent disable or delete updates the row before it cancels the
    /// deliveries, so it either waits for this transaction (and then cancels what was inserted) or went first (and, with the WHERE re-evaluated after the
    /// wait, the subscription is not selected).
    /// </summary>
    internal const string SelectSubscriptionsSql =
        "SELECT id, event_types FROM integrations.webhook_subscriptions WHERE status IN ('ACTIVE', 'SUSPENDED') AND deleted_at IS NULL ORDER BY id FOR SHARE";

    /// <inheritdoc />
    public async Task OnDispatchedAsync(OutboxDispatchedEvent dispatched, CancellationToken cancellationToken)
    {
        var subscriptions = await session.QueryAsync<SubscriptionRow>(SelectSubscriptionsSql, cancellationToken: cancellationToken);
        var entityKey = EntityKeys.Derive(dispatched.Type, dispatched.Payload, dispatched.Id);
        var matching = subscriptions
            .Where(subscription => EventTypePattern.MatchesAny(subscription.EventTypes, dispatched.Type))
            .Where(subscription => !IsOwnSuspension(dispatched.Type, entityKey, subscription.Id))
            .ToList();
        if (matching.Count == 0)
        {
            return;
        }

        var now = clock.UtcNow;
        foreach (var subscription in matching)
        {
            var delivery = new NewDelivery(
                Guid.CreateVersion7(),
                subscription.Id,
                dispatched.Id,
                dispatched.Type,
                entityKey,
                dispatched.OccurredAt,
                dispatched.BranchId,
                dispatched.ActorId,
                dispatched.SchemaVersion,
                dispatched.Payload,
                now);
            await session.ExecuteAsync(WebhookDeliveryStore.InsertSql, WebhookDeliveryStore.ToParameters(delivery), cancellationToken);
        }
    }

    private static bool IsOwnSuspension(string eventType, string entityKey, Guid subscriptionId) =>
        eventType == "webhook.suspended" && Guid.TryParse(entityKey, out var webhookId) && webhookId == subscriptionId;

    private sealed class SubscriptionRow
    {
        public Guid Id { get; set; }

        public string[] EventTypes { get; set; } = [];
    }
}
