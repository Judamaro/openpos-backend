// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="GoodsReceipt"/> to its table.</summary>
internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts");
        builder.HasKey(receipt => receipt.Id);
        builder.Ignore(receipt => receipt.DomainEvents);
        builder.Property(receipt => receipt.Status).HasUpperSnakeConversion(20);
        builder.Property(receipt => receipt.SupplierInvoiceNumber).HasMaxLength(GoodsReceipt.MaxInvoiceNumber);
        builder.Property(receipt => receipt.Note).HasMaxLength(GoodsReceipt.MaxNote);
        builder.Property(receipt => receipt.Total).HasColumnType("numeric(19,4)");
        builder.HasIndex(receipt => receipt.Number).IsUnique();
        builder.HasIndex(receipt => new { receipt.SupplierId, receipt.Status });
        builder.HasIndex(receipt => receipt.PurchaseOrderId);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(receipt => receipt.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(receipt => receipt.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(receipt => receipt.Lines).WithOne().HasForeignKey(line => line.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(receipt => receipt.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
