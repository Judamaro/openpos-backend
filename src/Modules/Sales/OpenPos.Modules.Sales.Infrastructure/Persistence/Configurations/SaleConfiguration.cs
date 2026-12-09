// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of sale.</summary>
internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales", table =>
        {
            table.HasCheckConstraint(
                "ck_sales_status",
                "status IN ('DRAFT','PARKED','SPLIT','PARTIALLY_PAID','COMPLETED','CANCELLED','DISCARDED','VOIDED','VOID_PENDING_FISCAL')");
            table.HasCheckConstraint("ck_sales_doc_discount_source", "doc_discount_source IN ('MANUAL', 'LOYALTY', 'COUPON')");
            table.HasCheckConstraint("ck_sales_totals", "total >= 0 AND subtotal >= 0 AND tax_total >= 0 AND discount_total >= 0");
        });
        builder.HasKey(sale => sale.Id);
        builder.Property(sale => sale.Id).ValueGeneratedNever();
        builder.Ignore(sale => sale.DomainEvents);
        builder.Ignore(sale => sale.IsEditable);
        builder.Ignore(sale => sale.HasDocumentDiscount);
        builder.Ignore(sale => sale.TaxBreakdown);
        builder.Ignore(sale => sale.Payable);
        builder.Ignore(sale => sale.DiscountableBase);
        builder.Ignore(sale => sale.PurchaseAmount);
        builder.Ignore(sale => sale.LayawayBalance);
        builder.Property(sale => sale.Status).HasUpperSnakeConversion(30);
        builder.Property(sale => sale.TicketNumber).HasMaxLength(40);
        builder.Property(sale => sale.Currency).IsRequired().HasMaxLength(10);
        builder.Property(sale => sale.RoundingModeSnapshot).HasUpperSnakeConversion(20);
        builder.Property(sale => sale.Subtotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.DiscountTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.TaxTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.Total).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.RoundingAdjustment).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.PaidTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.ChangeTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.Note).HasMaxLength(500);
        builder.Property(sale => sale.CatalogSnapshotVersion).HasMaxLength(200);
        builder.Property(sale => sale.ProvisionalTicketNumber).HasMaxLength(60);
        builder.Property(sale => sale.VoidReason).HasMaxLength(40);
        builder.Property(sale => sale.VoidNote).HasMaxLength(500);
        builder.Property(sale => sale.CancelReason).HasMaxLength(500);
        builder.Property(sale => sale.PrintStatus).IsRequired().HasMaxLength(20);
        builder.Property(sale => sale.DocDiscountType).HasConversion(new NullableDiscountKindConverter()).HasMaxLength(10);
        builder.Property(sale => sale.DocDiscountValue).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.DocDiscountReason).HasMaxLength(40);
        builder.Property(sale => sale.DocDiscountAmount).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.DocDiscountSource).HasUpperSnakeConversion(10);
        builder.Property(sale => sale.DocDiscountCouponCode).HasMaxLength(30);
        builder.Property(sale => sale.ParkedLabel).HasMaxLength(Sale.MaxParkLabelLength);
        builder.PrimitiveCollection(sale => sale.SplitInto).HasColumnType("uuid[]");

        builder.HasMany(sale => sale.Lines).WithOne().HasForeignKey(line => line.SaleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(sale => sale.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(sale => sale.Payments).WithOne().HasForeignKey(payment => payment.SaleId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(sale => sale.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(sale => new { sale.CashSessionId, sale.Status });
        builder.HasIndex(sale => new { sale.CustomerId, sale.CompletedAt }).IsDescending(false, true);
        builder.HasIndex(sale => new { sale.BranchId, sale.CompletedAt });
        builder.HasIndex(sale => new { sale.RegisterId, sale.TicketNumber }).IsUnique().HasFilter("ticket_number IS NOT NULL");
        builder.HasIndex(sale => sale.LastActivityAt).HasFilter("status IN ('DRAFT', 'PARKED')");
        builder.HasIndex(sale => sale.RegisterId).HasFilter("status = 'PARKED'");
        builder.HasIndex(sale => new { sale.BranchId, sale.LayawayExpiresAt }).HasFilter("status = 'PARTIALLY_PAID'");
        builder.HasIndex(sale => sale.SplitFromId).HasFilter("split_from_id IS NOT NULL");
    }
}
