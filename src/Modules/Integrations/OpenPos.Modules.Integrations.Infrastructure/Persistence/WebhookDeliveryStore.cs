// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence;

/// <summary>SQL of the deliveries shared by the API handlers and the outbox fan-out.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class WebhookDeliveryStore(IDbSession session) : IWebhookDeliveryStore
{
    /// <summary>Inserts a PENDING delivery due now, unless an unfinished one of the same event and subscription exists. Parameters: the properties of <see cref="NewDelivery"/>.</summary>
    internal const string InsertSql =
        """
        INSERT INTO integrations.webhook_deliveries
            (id, subscription_id, event_id, event_type, entity_key, occurred_at, branch_id, actor_id, schema_version, payload, status, attempts, next_attempt_at, created_at)
        VALUES
            (@Id, @SubscriptionId, @EventId, @EventType, @EntityKey, @OccurredAt, @BranchId, @ActorId, @SchemaVersion, CAST(@Payload AS jsonb), 'PENDING', 0, @Now, @Now)
        ON CONFLICT (subscription_id, event_id) WHERE status IN ('PENDING', 'RETRYING') DO NOTHING
        """;

    /// <summary>Cancels the unfinished deliveries of a subscription. Parameters: <c>subscriptionId</c> and <c>now</c>. Callers update the subscription row first, in the same transaction.</summary>
    internal const string CancelSql =
        """
        UPDATE integrations.webhook_deliveries
        SET status = 'CANCELLED', completed_at = @now, next_attempt_at = NULL, leased_until = NULL
        WHERE subscription_id = @subscriptionId AND status IN ('PENDING', 'RETRYING')
        """;

    /// <inheritdoc />
    public async Task<DeliverySource?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<SourceRow>(
            """
            SELECT id, subscription_id, event_id, event_type, entity_key, occurred_at, branch_id, actor_id, schema_version, CAST(payload AS text) AS payload, status
            FROM integrations.webhook_deliveries WHERE id = @id
            """,
            new { id },
            cancellationToken);
        return row is null
            ? null
            : new DeliverySource(
                row.Id,
                row.SubscriptionId,
                row.EventId,
                row.EventType,
                row.EntityKey,
                new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)),
                row.BranchId,
                row.ActorId,
                row.SchemaVersion,
                row.Payload,
                Enum.Parse<DeliveryStatus>(row.Status, ignoreCase: true));
    }

    /// <inheritdoc />
    public async Task<bool> TryEnqueueAsync(NewDelivery delivery, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(InsertSql, ToParameters(delivery), cancellationToken) > 0;

    /// <inheritdoc />
    public Task<int> CancelPendingAsync(Guid subscriptionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(CancelSql, new { subscriptionId, now = now.UtcDateTime }, cancellationToken);

    /// <summary>Converts a delivery to the parameters of <see cref="InsertSql"/> (UTC date-times for PostgreSQL).</summary>
    /// <param name="delivery">The delivery.</param>
    /// <returns>The parameter object.</returns>
    internal static object ToParameters(NewDelivery delivery) =>
        new
        {
            delivery.Id,
            delivery.SubscriptionId,
            delivery.EventId,
            delivery.EventType,
            delivery.EntityKey,
            OccurredAt = delivery.OccurredAt.UtcDateTime,
            delivery.BranchId,
            delivery.ActorId,
            delivery.SchemaVersion,
            delivery.Payload,
            Now = delivery.Now.UtcDateTime,
        };

    private sealed class SourceRow
    {
        public Guid Id { get; set; }

        public Guid SubscriptionId { get; set; }

        public Guid EventId { get; set; }

        public string EventType { get; set; } = string.Empty;

        public string EntityKey { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; }

        public Guid? BranchId { get; set; }

        public Guid? ActorId { get; set; }

        public int SchemaVersion { get; set; }

        public string Payload { get; set; } = "{}";

        public string Status { get; set; } = string.Empty;
    }
}
