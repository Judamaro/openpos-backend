// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Configurations;

internal sealed class SyncConflictConfiguration : IEntityTypeConfiguration<SyncConflict>
{
    public void Configure(EntityTypeBuilder<SyncConflict> builder)
    {
        builder.ToTable(
            "sync_conflicts",
            table => table.HasCheckConstraint("ck_sync_conflicts_status", "status IN ('OPEN', 'RESOLVED')"));
        builder.HasKey(conflict => conflict.Id);
        builder.Property(conflict => conflict.Id).ValueGeneratedNever();
        builder.Property(conflict => conflict.Kind).HasMaxLength(40).IsRequired();
        builder.Property(conflict => conflict.EntityType).HasMaxLength(40).IsRequired();
        builder.Property(conflict => conflict.ClientVersion).HasColumnType("jsonb").IsRequired();
        builder.Property(conflict => conflict.ServerVersion).HasColumnType("jsonb").IsRequired();
        builder.Property(conflict => conflict.Status).HasMaxLength(20).IsRequired();
        builder.Property(conflict => conflict.Resolution).HasMaxLength(20);
        builder.Property(conflict => conflict.Note).HasMaxLength(500);
        builder.HasIndex(conflict => conflict.OpId);
        builder.HasIndex(conflict => new { conflict.Status, conflict.CreatedAt });
    }
}
