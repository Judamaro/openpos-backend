// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of sale line tax.</summary>
internal sealed class SaleLineTaxConfiguration : IEntityTypeConfiguration<SaleLineTax>
{
    public void Configure(EntityTypeBuilder<SaleLineTax> builder)
    {
        builder.ToTable("sale_line_taxes");
        builder.HasKey(tax => tax.Id);
        builder.Property(tax => tax.Id).ValueGeneratedNever();
        builder.Property(tax => tax.Name).IsRequired().HasMaxLength(120);
        builder.Property(tax => tax.Type).HasUpperSnakeConversion(20);
        builder.Property(tax => tax.Rate).HasColumnType("numeric(19,6)");
        builder.Property(tax => tax.FiscalCode).HasMaxLength(20);
        builder.Property(tax => tax.Base).HasColumnType("numeric(19,4)");
        builder.Property(tax => tax.Amount).HasColumnType("numeric(19,4)");
        builder.HasIndex(tax => tax.SaleLineId);
    }
}
