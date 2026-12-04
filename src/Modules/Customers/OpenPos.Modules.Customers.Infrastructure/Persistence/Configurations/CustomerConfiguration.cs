// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the <see cref="Customer"/> aggregate.</summary>
internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(customer => customer.Id);
        builder.Ignore(customer => customer.DomainEvents);
        builder.Ignore(customer => customer.IsAnonymized);
        builder.Property(customer => customer.Type).HasUpperSnakeConversion(20);
        builder.Property(customer => customer.Status).HasUpperSnakeConversion(20);
        builder.Property(customer => customer.FullName).IsRequired().HasMaxLength(200);
        builder.Property(customer => customer.DocumentType).HasMaxLength(10);
        builder.Property(customer => customer.DocumentNumber).HasMaxLength(30);
        builder.Property(customer => customer.PhoneE164).HasMaxLength(20);
        builder.Property(customer => customer.Email).HasMaxLength(254);
        builder.Property(customer => customer.Address).HasMaxLength(300);
        builder.Property(customer => customer.City).HasMaxLength(100);
        builder.Property(customer => customer.TaxRegime).HasMaxLength(60);
        builder.Property(customer => customer.PrivacyPolicyVersion).HasMaxLength(40);
        builder.Property(customer => customer.Notes).HasMaxLength(1000);
        builder.Property(customer => customer.FiscalDataJson).HasColumnName("fiscal_data").HasColumnType("jsonb");
        builder.Property(customer => customer.SearchText).IsRequired();
        builder.Property(customer => customer.CreditEnabled).HasDefaultValue(false);
        builder.Property(customer => customer.CreditLimit).HasColumnType("numeric(19,4)").HasDefaultValue(0m);
        builder.ToTable(table => table.HasCheckConstraint("ck_customers_credit_limit", "credit_limit >= 0"));

        // CLI-01 RN-2: each value is unique when present. The unique e-mail index is on lower(email) and, like the trigram index of the
        // search, is created with SQL in the migration.
        builder.HasIndex(customer => new { customer.DocumentType, customer.DocumentNumber }).IsUnique().HasFilter("document_number IS NOT NULL");
        builder.HasIndex(customer => customer.PhoneE164).IsUnique().HasFilter("phone_e164 IS NOT NULL");
    }
}
