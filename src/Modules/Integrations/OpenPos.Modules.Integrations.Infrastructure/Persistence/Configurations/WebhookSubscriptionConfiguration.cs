// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="WebhookSubscription"/> to its table.</summary>
internal sealed class WebhookSubscriptionConfiguration : IEntityTypeConfiguration<WebhookSubscription>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookSubscription> builder)
    {
        builder.ToTable("webhook_subscriptions");
        builder.HasKey(subscription => subscription.Id);
        builder.Ignore(subscription => subscription.DomainEvents);
        builder.Ignore(subscription => subscription.IsDeleted);
        builder.Ignore(subscription => subscription.IsPluginOwned);
        builder.Property(subscription => subscription.Url).IsRequired().HasMaxLength(WebhookLimits.MaxUrl);
        builder.Property(subscription => subscription.Description).HasMaxLength(WebhookLimits.MaxDescription);
        builder.Property(subscription => subscription.EventTypes).HasColumnType("text[]");
        builder.Property(subscription => subscription.SecretEncrypted).IsRequired().HasMaxLength(500);
        builder.Property(subscription => subscription.PreviousSecretEncrypted).HasMaxLength(500);
        builder.Property(subscription => subscription.Status).HasUpperSnakeConversion(20);
        builder.Property(subscription => subscription.OwnerPluginId).HasMaxLength(100);
        builder.HasIndex(subscription => subscription.Status).HasFilter("deleted_at IS NULL");
    }
}
