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
    /// <summary>Selects, without locks, the subscriptions that receive events; only those whose patterns match are then locked by <see cref="LockMatchingSql"/>.</summary>
    internal const string SelectSubscriptionsSql =
        "SELECT id, event_types FROM integrations.webhook_subscriptions WHERE status IN ('ACTIVE', 'SUSPENDED') AND deleted_at IS NULL";

    /// <summary>
    /// Locks <c>FOR SHARE</c> the matching subscriptions (parameter <c>ids</c>) and reads them again. A concurrent disable or delete updates the row before
    /// it cancels the deliveries, so it either waits for this transaction (and then cancels what was inserted) or went first (and, with the WHERE
    /// re-evaluated after the wait, the subscription is not selected). A subscription the event cannot reach is never locked, so unrelated writes do not
    /// stall the dispatch.
    /// </summary>
    internal const string LockMatchingSql =
        "SELECT id, event_types FROM integrations.webhook_subscriptions WHERE id = ANY(@ids) AND status IN ('ACTIVE', 'SUSPENDED') AND deleted_at IS NULL ORDER BY id FOR SHARE";

    /// <inheritdoc />
    public async Task OnDispatchedAsync(OutboxDispatchedEvent dispatched, CancellationToken cancellationToken)
    {
        var entityKey = EntityKeys.Derive(dispatched.Type, dispatched.Payload, dispatched.Id);
        var candidates = Matching(await session.QueryAsync<SubscriptionRow>(SelectSubscriptionsSql, cancellationToken: cancellationToken), dispatched.Type, entityKey);
        if (candidates.Count == 0)
        {
            return;
        }

        // Re-filtered with the values read under the lock: a pattern edited meanwhile is honoured.
        var locked = await session.QueryAsync<SubscriptionRow>(
            LockMatchingSql,
            new { ids = candidates.Select(subscription => subscription.Id).ToArray() },
            cancellationToken);
        var matching = Matching(locked, dispatched.Type, entityKey);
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

    private static List<SubscriptionRow> Matching(IEnumerable<SubscriptionRow> subscriptions, string eventType, string entityKey) =>
        subscriptions
            .Where(subscription => EventTypePattern.MatchesAny(subscription.EventTypes, eventType))
            .Where(subscription => !IsOwnSuspension(eventType, entityKey, subscription.Id))
            .ToList();

    private static bool IsOwnSuspension(string eventType, string entityKey, Guid subscriptionId) =>
        eventType == "webhook.suspended" && Guid.TryParse(entityKey, out var webhookId) && webhookId == subscriptionId;

    private sealed class SubscriptionRow
    {
        public Guid Id { get; set; }

        public string[] EventTypes { get; set; } = [];
    }
}
