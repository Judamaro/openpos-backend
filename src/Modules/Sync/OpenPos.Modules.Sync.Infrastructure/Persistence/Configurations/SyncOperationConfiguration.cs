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
        builder.HasIndex(operation => new { operation.TerminalId, operation.ReceivedAt });
    }
}
