// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="PluginRegistrySource"/> to its table.</summary>
internal sealed class PluginRegistrySourceConfiguration : IEntityTypeConfiguration<PluginRegistrySource>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PluginRegistrySource> builder)
    {
        builder.ToTable("plugin_registry_sources");
        builder.HasKey(source => source.Id);
        builder.Ignore(source => source.DomainEvents);
        builder.Property(source => source.Name).IsRequired().HasMaxLength(100);
        builder.Property(source => source.Url).IsRequired().HasMaxLength(WebhookLimits.MaxUrl);
        builder.Property(source => source.TrustedKeys).HasColumnType("text[]");
    }
}
