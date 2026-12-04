// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockTransfer"/> to its table.</summary>
internal sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("stock_transfers");
        builder.HasKey(transfer => transfer.Id);
        builder.Ignore(transfer => transfer.DomainEvents);
        builder.Property(transfer => transfer.Status).HasUpperSnakeConversion(20);
        builder.Property(transfer => transfer.Note).HasMaxLength(500);
        builder.HasIndex(transfer => transfer.Number).IsUnique();
        builder.HasIndex(transfer => new { transfer.FromBranchId, transfer.Status });
        builder.HasIndex(transfer => new { transfer.ToBranchId, transfer.Status });
        builder.ToTable(table => table.HasCheckConstraint("ck_stock_transfers_different_branches", "from_branch_id <> to_branch_id"));
        builder.HasMany(transfer => transfer.Lines).WithOne().HasForeignKey(line => line.TransferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(transfer => transfer.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
