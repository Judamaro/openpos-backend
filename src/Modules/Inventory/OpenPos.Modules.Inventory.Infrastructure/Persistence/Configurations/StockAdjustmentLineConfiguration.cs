// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockAdjustmentLine"/> to its table.</summary>
internal sealed class StockAdjustmentLineConfiguration : IEntityTypeConfiguration<StockAdjustmentLine>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockAdjustmentLine> builder)
    {
        builder.ToTable("stock_adjustment_lines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.QuantityDelta).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitCost).HasColumnType("numeric(19,4)");
        builder.HasIndex(line => line.AdjustmentId);
    }
}
