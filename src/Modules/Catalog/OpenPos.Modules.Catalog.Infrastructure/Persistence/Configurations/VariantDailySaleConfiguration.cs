// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>variant_daily_sales</c>.</summary>
internal sealed class VariantDailySaleConfiguration : IEntityTypeConfiguration<VariantDailySale>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<VariantDailySale> builder)
    {
        builder.ToTable("variant_daily_sales");
        builder.HasKey(sale => new { sale.VariantId, sale.Day });
        builder.Property(sale => sale.Units).HasColumnType("numeric(19,3)");
        builder.HasIndex(sale => sale.Day);
    }
}
