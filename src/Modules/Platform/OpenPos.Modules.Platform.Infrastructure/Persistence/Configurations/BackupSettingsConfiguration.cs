// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="BackupSettings" /> to the singleton table <c>platform.backup_settings</c>.</summary>
internal sealed class BackupSettingsConfiguration : IEntityTypeConfiguration<BackupSettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BackupSettings> builder)
    {
        builder.ToTable("backup_settings", table =>
        {
            table.HasCheckConstraint("ck_backup_settings_singleton", "id = 1");
            table.HasCheckConstraint("ck_backup_settings_hour", "schedule_hour BETWEEN 0 AND 23");
        });
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.DestinationPath).HasMaxLength(500);
    }
}
