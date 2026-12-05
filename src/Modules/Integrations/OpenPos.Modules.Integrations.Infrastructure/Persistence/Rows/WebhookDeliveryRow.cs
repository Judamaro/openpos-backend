// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Rows;

/// <summary>A row of <c>webhook_deliveries</c>: one event on its way to one subscription. Written with SQL (fan-out, claims, results); mapped here for the migrations.</summary>
internal sealed class WebhookDeliveryRow
{
    /// <summary>Gets or sets the identifier (<c>X-POS-Delivery-Id</c>).</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the subscription.</summary>
    public Guid SubscriptionId { get; set; }

    /// <summary>Gets or sets the event (<c>X-POS-Event-Id</c>).</summary>
    public Guid EventId { get; set; }

    /// <summary>Gets or sets the wire name of the event.</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>Gets or sets the key that orders the deliveries of the subscription.</summary>
    public string EntityKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the instant of the event.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Gets or sets the branch of the event.</summary>
    public Guid? BranchId { get; set; }

    /// <summary>Gets or sets the actor of the event.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Gets or sets the schema version of the payload.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>Gets or sets the JSON payload as the outbox stored it.</summary>
    public string Payload { get; set; } = "{}";

    /// <summary>Gets or sets the status.</summary>
    public DeliveryStatus Status { get; set; }

    /// <summary>Gets or sets the attempts made.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets when the next attempt is due.</summary>
    public DateTimeOffset? NextAttemptAt { get; set; }

    /// <summary>Gets or sets the instant until which a worker owns the delivery.</summary>
    public DateTimeOffset? LeasedUntil { get; set; }

    /// <summary>Gets or sets the HTTP status of the last attempt.</summary>
    public int? LastResponseCode { get; set; }

    /// <summary>Gets or sets the error of the last attempt.</summary>
    public string? LastError { get; set; }

    /// <summary>Gets or sets the instant the delivery finished.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Gets or sets the instant the delivery was queued.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
