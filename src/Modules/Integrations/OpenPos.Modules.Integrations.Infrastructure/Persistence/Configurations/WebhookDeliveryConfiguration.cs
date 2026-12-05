// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="WebhookDeliveryRow"/> to its table.</summary>
internal sealed class WebhookDeliveryConfiguration : IEntityTypeConfiguration<WebhookDeliveryRow>
{
    private const string Open = "status IN ('PENDING', 'RETRYING')";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookDeliveryRow> builder)
    {
        builder.ToTable("webhook_deliveries");
        builder.HasKey(delivery => delivery.Id);
        builder.Property(delivery => delivery.EventType).IsRequired().HasMaxLength(WebhookLimits.MaxEventType);
        builder.Property(delivery => delivery.EntityKey).IsRequired().HasMaxLength(200);
        builder.Property(delivery => delivery.Payload).IsRequired().HasColumnType("jsonb");
        builder.Property(delivery => delivery.Status).HasUpperSnakeConversion(20);
        builder.Property(delivery => delivery.LastError).HasMaxLength(1000);
        builder.HasOne<WebhookSubscription>().WithMany().HasForeignKey(delivery => delivery.SubscriptionId).OnDelete(DeleteBehavior.Restrict);

        // One unfinished delivery per subscription and event: the retry of an outbox event cannot duplicate it, a redelivery of a finished one can.
        builder.HasIndex(delivery => new { delivery.SubscriptionId, delivery.EventId }).IsUnique().HasDatabaseName("ux_webhook_deliveries_open").HasFilter(Open);
        builder.HasIndex(delivery => new { delivery.Status, delivery.NextAttemptAt }).HasFilter(Open);
        builder.HasIndex(delivery => new { delivery.SubscriptionId, delivery.EntityKey }).HasFilter(Open);
        builder.HasIndex(delivery => new { delivery.SubscriptionId, delivery.CreatedAt });
        builder.HasIndex(delivery => delivery.CompletedAt).HasFilter("completed_at IS NOT NULL");
    }
}
