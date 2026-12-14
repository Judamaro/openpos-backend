// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Configurations;

internal sealed class SyncOperationConfiguration : IEntityTypeConfiguration<SyncOperation>
{
    public void Configure(EntityTypeBuilder<SyncOperation> builder)
    {
        builder.ToTable(
            "sync_operations",
            table => table.HasCheckConstraint("ck_sync_operations_status", "status IN ('APPLIED', 'CONFLICT', 'REJECTED')"));
        builder.HasKey(operation => operation.Id);
        builder.Property(operation => operation.Id).HasColumnName("op_id").ValueGeneratedNever();
        builder.Property(operation => operation.Type).HasMaxLength(60).IsRequired();
        builder.Property(operation => operation.Status).HasMaxLength(20).IsRequired();
        builder.Property(operation => operation.Result).HasColumnType("jsonb").IsRequired();
        builder.Property(operation => operation.SaleFlagged).HasDefaultValueSql("false");
        builder.HasIndex(operation => new { operation.TerminalId, operation.ReceivedAt });

        // What the repair of sync_applied reads: the sale operations that nobody has flagged yet (empty once every sale is marked).
        builder.HasIndex(operation => operation.Id)
            .HasDatabaseName("ix_sync_operations_sale_unflagged")
            .HasFilter("type = 'sale.completed_offline' AND status IN ('APPLIED', 'CONFLICT') AND document_id IS NOT NULL AND NOT sale_flagged");
    }
}
