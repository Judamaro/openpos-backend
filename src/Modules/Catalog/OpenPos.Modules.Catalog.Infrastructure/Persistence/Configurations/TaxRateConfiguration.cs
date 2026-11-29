// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps tax rates to the <c>catalog</c> schema.</summary>
internal sealed class TaxRateConfiguration : IEntityTypeConfiguration<TaxRate>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TaxRate> builder)
    {
        builder.ToTable("tax_rates");
        builder.HasKey(rate => rate.Id);
        builder.Ignore(rate => rate.DomainEvents);
        builder.Ignore(rate => rate.Period);
        builder.Ignore(rate => rate.Lineage);
        builder.Property(rate => rate.Name).IsRequired().HasMaxLength(100);
        builder.Property(rate => rate.Type).HasUpperSnakeConversion(20);
        builder.Property(rate => rate.Rate).HasColumnType("numeric(9,6)");
        builder.Property(rate => rate.FiscalCode).HasMaxLength(10);
        builder.Property(rate => rate.ValidFrom).HasColumnType("date");
        builder.Property(rate => rate.ValidTo).HasColumnType("date");
        builder.Property(rate => rate.Status).HasUpperSnakeConversion(20);
        builder.ToTable(table => table.HasCheckConstraint("ck_tax_rates_period", "valid_to IS NULL OR valid_from IS NULL OR valid_to >= valid_from"));
    }
}
