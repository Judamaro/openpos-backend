// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps product variants to the <c>catalog</c> schema.</summary>
internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.ToTable("product_variants");
        builder.HasKey(variant => variant.Id);
        builder.Ignore(variant => variant.DomainEvents);
        builder.Property(variant => variant.Sku).IsRequired().HasMaxLength(64);
        builder.Property(variant => variant.NameSuffix).HasMaxLength(100);
        builder.Property(variant => variant.Price).HasColumnType("numeric(19,4)");
        builder.Property(variant => variant.Cost).HasColumnType("numeric(19,4)");
        builder.Property(variant => variant.LowStockThreshold).HasColumnType("numeric(19,3)");
        builder.Property(variant => variant.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(variant => variant.ProductId);
        builder.HasIndex(variant => variant.UpdatedAt);
        builder.HasOne<Product>().WithMany().HasForeignKey(variant => variant.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(variant => variant.Barcodes).WithOne().HasForeignKey(variant => variant.VariantId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(variant => variant.Barcodes).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(variant => variant.OptionValues).WithOne().HasForeignKey(item => item.VariantId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(variant => variant.OptionValues).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasQueryFilter(variant => variant.DeletedAt == null);
        builder.ToTable(table => table.HasCheckConstraint("ck_product_variants_price", "price >= 0 AND cost >= 0"));

        // Unique lower(sku) among non-deleted variants is an expression index: created with raw SQL in the migration (ix_product_variants_sku_lower).
    }
}
