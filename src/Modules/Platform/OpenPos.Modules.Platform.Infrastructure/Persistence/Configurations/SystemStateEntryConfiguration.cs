// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="SystemStateEntry" /> to <c>platform.system_state</c>.</summary>
internal sealed class SystemStateEntryConfiguration : IEntityTypeConfiguration<SystemStateEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SystemStateEntry> builder)
    {
        builder.ToTable("system_state");
        builder.HasKey(entry => entry.Key);
        builder.Property(entry => entry.Key).HasMaxLength(100);
        builder.Property(entry => entry.Value).IsRequired();
    }
}
