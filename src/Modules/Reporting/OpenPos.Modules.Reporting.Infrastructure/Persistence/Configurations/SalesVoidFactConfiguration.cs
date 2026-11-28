// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>sales_void_facts</c>.</summary>
internal sealed class SalesVoidFactConfiguration : IEntityTypeConfiguration<SalesVoidFact>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SalesVoidFact> builder)
    {
        builder.ToTable("sales_void_facts");
        builder.HasKey(fact => new { fact.SaleDate, fact.VoidDate, fact.BranchId, fact.RegisterId, fact.CashierId, fact.VariantId });
        builder.Property(fact => fact.Units).HasColumnType("numeric(19,3)");
        builder.Property(fact => fact.Gross).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Discounts).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Net).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Tax).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Total).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Cost).HasColumnType("numeric(19,4)");
        builder.HasIndex(fact => fact.VoidDate);
    }
}
