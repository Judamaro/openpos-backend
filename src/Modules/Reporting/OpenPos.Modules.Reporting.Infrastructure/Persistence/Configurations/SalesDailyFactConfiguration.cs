// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>sales_daily_facts</c>.</summary>
internal sealed class SalesDailyFactConfiguration : IEntityTypeConfiguration<SalesDailyFact>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SalesDailyFact> builder)
    {
        builder.ToTable("sales_daily_facts");
        builder.HasKey(fact => new { fact.Date, fact.BranchId, fact.RegisterId, fact.CashierId, fact.VariantId });
        builder.Property(fact => fact.Units).HasColumnType("numeric(19,3)");
        builder.Property(fact => fact.Gross).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Discounts).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Net).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Tax).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Total).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Cost).HasColumnType("numeric(19,4)");
        builder.HasIndex(fact => new { fact.BranchId, fact.Date });
    }
}
