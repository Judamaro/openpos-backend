// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="PurchaseOrderLine"/> to its table.</summary>
internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever(); // lines added to a tracked aggregate must be inserted, not updated
        builder.Ignore(line => line.Pending);
        builder.Property(line => line.QuantityOrdered).HasColumnType("numeric(19,3)");
        builder.Property(line => line.QuantityReceived).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitCost).HasColumnType("numeric(19,4)");
        builder.HasIndex(line => new { line.PurchaseOrderId, line.VariantId }).IsUnique();
    }
}
