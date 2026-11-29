// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Backup" /> to <c>platform.backups</c>.</summary>
internal sealed class BackupConfiguration : IEntityTypeConfiguration<Backup>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Backup> builder)
    {
        builder.ToTable("backups", table => table.HasCheckConstraint("ck_backups_status", "status IN ('RUNNING','COMPLETED','FAILED','PRUNED')"));
        builder.HasKey(backup => backup.Id);
        builder.Property(backup => backup.Id).ValueGeneratedNever();
        builder.Property(backup => backup.Kind).HasUpperSnakeConversion(20);
        builder.Property(backup => backup.Status).HasUpperSnakeConversion(20);
        builder.Property(backup => backup.Checksum).HasMaxLength(64);
        builder.Property(backup => backup.FileName).HasMaxLength(200);
        builder.Property(backup => backup.CoreVersion).HasMaxLength(100);
        builder.Property(backup => backup.SchemaVersion).HasColumnType("jsonb");
        builder.Property(backup => backup.Destinations).HasColumnType("jsonb");
        builder.Property(backup => backup.Error).HasMaxLength(2000);
        builder.HasIndex(backup => new { backup.Status, backup.FinishedAt });
        builder.HasIndex(backup => new { backup.StartedAt, backup.Id });
    }
}
