// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Supplier"/> to its table.</summary>
internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers", table => table.HasCheckConstraint("ck_suppliers_payment_terms_days", "payment_terms_days BETWEEN 0 AND 365"));
        builder.HasKey(supplier => supplier.Id);
        builder.Ignore(supplier => supplier.DomainEvents);
        builder.Ignore(supplier => supplier.IsActive);
        builder.Property(supplier => supplier.Name).IsRequired().HasMaxLength(Supplier.MaxName);
        builder.Property(supplier => supplier.TaxId).HasMaxLength(Supplier.MaxTaxId);
        builder.Property(supplier => supplier.TaxIdNormalized).HasMaxLength(Supplier.MaxTaxId);
        builder.Property(supplier => supplier.Code).HasMaxLength(Supplier.MaxCode);
        builder.Property(supplier => supplier.Email).HasMaxLength(254);
        builder.Property(supplier => supplier.PhoneE164).HasMaxLength(20);
        builder.Property(supplier => supplier.Notes).HasMaxLength(Supplier.MaxNotes);
        builder.Property(supplier => supplier.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(supplier => supplier.TaxIdNormalized).IsUnique().HasFilter("tax_id_normalized IS NOT NULL");
        builder.HasIndex(supplier => supplier.Code).IsUnique().HasFilter("code IS NOT NULL");
        builder.HasIndex(supplier => supplier.Status);
    }
}
