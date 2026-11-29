// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>customer_product_stats</c>.</summary>
internal sealed class CustomerProductStatConfiguration : IEntityTypeConfiguration<CustomerProductStat>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CustomerProductStat> builder)
    {
        builder.ToTable("customer_product_stats");
        builder.HasKey(stat => new { stat.CustomerId, stat.VariantId });
        builder.Property(stat => stat.Sku).IsRequired().HasMaxLength(64);
        builder.Property(stat => stat.Name).IsRequired().HasMaxLength(200);
        builder.Property(stat => stat.Units).HasColumnType("numeric(19,3)");
        builder.HasIndex(stat => new { stat.CustomerId, stat.Units }).IsDescending(false, true);
    }
}
