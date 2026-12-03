// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="GoodsReceiptLine"/> to its table.</summary>
internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever(); // lines added to a tracked aggregate must be inserted, not updated
        builder.Property(line => line.Quantity).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitCost).HasColumnType("numeric(19,4)");
        builder.HasIndex(line => new { line.GoodsReceiptId, line.VariantId }).IsUnique();
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(line => line.PoLineId).OnDelete(DeleteBehavior.Restrict);
    }
}
