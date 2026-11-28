// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockDiscrepancy"/> to its table.</summary>
internal sealed class StockDiscrepancyConfiguration : IEntityTypeConfiguration<StockDiscrepancy>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockDiscrepancy> builder)
    {
        builder.ToTable("stock_discrepancies");
        builder.HasKey(discrepancy => discrepancy.Id);
        builder.Ignore(discrepancy => discrepancy.DomainEvents);
        builder.Property(discrepancy => discrepancy.QuantityShort).HasColumnType("numeric(19,3)");
        builder.Property(discrepancy => discrepancy.Status).HasUpperSnakeConversion(20);
        builder.Property(discrepancy => discrepancy.ResolutionNote).HasMaxLength(500);
        builder.HasIndex(discrepancy => new { discrepancy.BranchId, discrepancy.Status });
        builder.HasIndex(discrepancy => discrepancy.SaleId);
    }
}
