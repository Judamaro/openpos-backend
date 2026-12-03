// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="SupplierProduct"/> to its table.</summary>
internal sealed class SupplierProductConfiguration : IEntityTypeConfiguration<SupplierProduct>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SupplierProduct> builder)
    {
        builder.ToTable("supplier_products");
        builder.HasKey(product => product.Id);
        builder.Ignore(product => product.DomainEvents);
        builder.Property(product => product.SupplierSku).HasMaxLength(SupplierProduct.MaxSupplierSku);
        builder.Property(product => product.LastCost).HasColumnType("numeric(19,4)");
        builder.HasOne<Supplier>().WithMany().HasForeignKey(product => product.SupplierId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(product => new { product.SupplierId, product.VariantId }).IsUnique();

        // COM-01 RN-3: at most one preferred supplier per variant (the handler serializes the writers; this index is the backstop).
        builder.HasIndex(product => product.VariantId).IsUnique().HasDatabaseName("ix_supplier_products_preferred_variant").HasFilter("is_preferred");
    }
}
