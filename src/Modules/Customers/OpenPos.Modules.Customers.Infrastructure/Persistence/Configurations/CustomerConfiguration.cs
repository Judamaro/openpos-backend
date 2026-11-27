// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Customers.Domain;

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("customers");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsAnonymized);
        b.Property(x => x.Type).HasUpperSnakeConversion(20);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.FullName).IsRequired().HasMaxLength(200);
        b.Property(x => x.DocumentType).HasMaxLength(10);
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.Property(x => x.PhoneE164).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.TaxRegime).HasMaxLength(60);
        b.Property(x => x.PrivacyPolicyVersion).HasMaxLength(40);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.FiscalDataJson).HasColumnName("fiscal_data").HasColumnType("jsonb");
        b.Property(x => x.SearchText).IsRequired();

        // CLI-01 RN-2: each value is unique when present. The unique e-mail index is on lower(email) and, like the trigram index of the
        // search, is created with SQL in the migration.
        b.HasIndex(x => new { x.DocumentType, x.DocumentNumber }).IsUnique().HasFilter("document_number IS NOT NULL");
        b.HasIndex(x => x.PhoneE164).IsUnique().HasFilter("phone_e164 IS NOT NULL");
    }
}
