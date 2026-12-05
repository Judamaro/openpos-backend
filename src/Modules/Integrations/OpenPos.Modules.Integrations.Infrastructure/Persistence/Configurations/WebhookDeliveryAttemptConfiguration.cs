// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="WebhookDeliveryAttemptRow"/> to its table.</summary>
internal sealed class WebhookDeliveryAttemptConfiguration : IEntityTypeConfiguration<WebhookDeliveryAttemptRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookDeliveryAttemptRow> builder)
    {
        builder.ToTable("webhook_delivery_attempts");
        builder.HasKey(attempt => attempt.Id);
        builder.Property(attempt => attempt.Status).IsRequired().HasMaxLength(20);
        builder.Property(attempt => attempt.ResponseExcerpt).HasMaxLength(WebhookLimits.ResponseExcerptBytes * 4);
        builder.Property(attempt => attempt.Error).HasMaxLength(1000);
        builder.HasOne<WebhookDeliveryRow>().WithMany().HasForeignKey(attempt => attempt.DeliveryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(attempt => new { attempt.DeliveryId, attempt.Attempt });
    }
}
