// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of sale line.</summary>
internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> builder)
    {
        builder.ToTable("sale_lines", table =>
        {
            table.HasCheckConstraint("ck_sale_lines_quantity", "quantity > 0 AND quantity <= 99999");
            table.HasCheckConstraint("ck_sale_lines_amounts", "unit_price >= 0 AND total >= 0 AND net_amount >= 0 AND tax_amount >= 0");
        });
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Ignore(line => line.HasLineDiscount);
        builder.Ignore(line => line.EffectiveDiscountPercent);
        builder.Property(line => line.Sku).HasColumnName("sku_snapshot").IsRequired().HasMaxLength(64);
        builder.Property(line => line.Name).HasColumnName("name_snapshot").IsRequired().HasMaxLength(200);
        builder.Property(line => line.SellBy).HasUpperSnakeConversion(10);
        builder.Property(line => line.Uom).HasMaxLength(20);
        builder.Property(line => line.Quantity).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitPrice).HasColumnType("numeric(19,4)");
        builder.Property(line => line.UnitCostSnapshot).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountType).HasConversion(new NullableDiscountKindConverter()).HasMaxLength(10);
        builder.Property(line => line.DiscountValue).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountReasonCode).HasMaxLength(40);
        builder.Property(line => line.Note).HasMaxLength(200);
        builder.Property(line => line.GrossAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DocumentDiscountShare).HasColumnType("numeric(19,4)");
        builder.Property(line => line.NetAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.TaxAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.Total).HasColumnType("numeric(19,4)");
        builder.Property(line => line.TaxProfile).HasColumnName("tax_profile_snapshot").HasColumnType("jsonb").HasConversion(
            new TaxProfileSnapshotConverter(),
            new ValueComparer<TaxProfileSnapshot>(
                (left, right) => TaxProfileSnapshotConverter.ToJson(left!) == TaxProfileSnapshotConverter.ToJson(right!),
                snapshot => TaxProfileSnapshotConverter.ToJson(snapshot).GetHashCode(),
                snapshot => TaxProfileSnapshotConverter.FromJson(TaxProfileSnapshotConverter.ToJson(snapshot))));

        builder.HasMany(line => line.Taxes).WithOne().HasForeignKey(tax => tax.SaleLineId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(line => line.Taxes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property(line => line.IsModifier).HasDefaultValue(false);
        builder.HasOne<SaleLine>().WithMany().HasForeignKey(line => line.ParentLineId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(line => line.ParentLineId);

        builder.HasIndex(line => new { line.SaleId, line.LineNo }).IsUnique();
        builder.HasIndex(line => line.VariantId);
    }
}
