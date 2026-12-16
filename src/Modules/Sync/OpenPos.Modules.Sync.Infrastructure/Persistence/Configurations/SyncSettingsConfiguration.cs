// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the single-row offline settings.</summary>
internal sealed class SyncSettingsConfiguration : IEntityTypeConfiguration<SyncSettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SyncSettings> builder)
    {
        builder.ToTable(
            "sync_settings",
            table =>
            {
                table.HasCheckConstraint("ck_sync_settings_single_row", "id = 1");
                table.HasCheckConstraint("ck_sync_settings_ticket_block_size", "ticket_block_size >= 10 AND ticket_block_size <= 10000");
                table.HasCheckConstraint("ck_sync_settings_conflict_pii_retention_days", "conflict_pii_retention_days >= 7 AND conflict_pii_retention_days <= 3650");
            });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.ConflictPiiRetentionDays).HasDefaultValue(SyncLimits.DefaultConflictPiiRetentionDays);
    }
}
