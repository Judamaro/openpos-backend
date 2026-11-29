// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps the 30-day sales projection to the <c>catalog</c> schema.</summary>
internal sealed class VariantSalesStatConfiguration : IEntityTypeConfiguration<VariantSalesStat>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<VariantSalesStat> builder)
    {
        builder.ToTable("variant_sales_stats");
        builder.HasKey(stat => stat.VariantId);
        builder.Property(stat => stat.Units30d).HasColumnName("units_30d").HasColumnType("numeric(19,3)");
    }
}
