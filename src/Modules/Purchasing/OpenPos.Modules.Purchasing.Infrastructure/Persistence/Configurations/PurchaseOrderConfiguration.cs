// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="PurchaseOrder"/> to its table.</summary>
internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders");
        builder.HasKey(order => order.Id);
        builder.Ignore(order => order.DomainEvents);
        builder.Ignore(order => order.IsReceivable);
        builder.Property(order => order.Status).HasUpperSnakeConversion(30);
        builder.Property(order => order.Note).HasMaxLength(PurchaseOrder.MaxNote);
        builder.Property(order => order.Currency).IsRequired().HasMaxLength(3);
        builder.Property(order => order.Subtotal).HasColumnType("numeric(19,4)");
        builder.Property(order => order.ExpectedAt).HasColumnType("date");
        builder.HasIndex(order => order.Number).IsUnique();
        builder.HasIndex(order => new { order.SupplierId, order.Status });
        builder.HasIndex(order => new { order.BranchId, order.Status });
        builder.HasOne<Supplier>().WithMany().HasForeignKey(order => order.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(order => order.Lines).WithOne().HasForeignKey(line => line.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
