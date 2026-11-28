// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps products to the <c>catalog</c> schema.</summary>
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(product => product.Id);
        builder.Ignore(product => product.DomainEvents);
        builder.Property(product => product.Name).IsRequired().HasMaxLength(200);
        builder.Property(product => product.Description).HasMaxLength(2000);
        builder.Property(product => product.Brand).HasMaxLength(100);
        builder.Property(product => product.SellBy).HasUpperSnakeConversion(10);
        builder.Property(product => product.Uom).IsRequired().HasMaxLength(10);
        builder.Property(product => product.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(product => product.CategoryId);
        builder.HasIndex(product => product.TaxProfileId);
        builder.HasIndex(product => product.UpdatedAt);
        builder.HasOne<Category>().WithMany().HasForeignKey(product => product.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxProfile>().WithMany().HasForeignKey(product => product.TaxProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasQueryFilter(product => product.DeletedAt == null);
    }
}
