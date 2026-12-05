// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Plugin"/> to its table.</summary>
internal sealed class PluginConfiguration : IEntityTypeConfiguration<Plugin>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Plugin> builder)
    {
        builder.ToTable("plugins");
        builder.HasKey(plugin => plugin.Id);
        builder.Ignore(plugin => plugin.DomainEvents);
        builder.Ignore(plugin => plugin.IsInstalled);
        builder.Property(plugin => plugin.Id).HasMaxLength(PluginLimits.MaxId);
        builder.Property(plugin => plugin.PluginVersion).IsRequired().HasMaxLength(100);
        builder.Property(plugin => plugin.Status).HasUpperSnakeConversion(20);
        builder.Property(plugin => plugin.Manifest).IsRequired().HasColumnType("jsonb");
        builder.Property(plugin => plugin.ManifestSignature).IsRequired().HasMaxLength(500);
        builder.Property(plugin => plugin.BaseUrl).IsRequired().HasMaxLength(WebhookLimits.MaxUrl);
        builder.Property(plugin => plugin.SettingsEncrypted);
        builder.Property(plugin => plugin.SecretEncrypted).IsRequired().HasMaxLength(500);
        builder.Property(plugin => plugin.ConsecutiveHookTimeouts).HasDefaultValue(0);
        builder.HasIndex(plugin => plugin.SourceId);
    }
}
