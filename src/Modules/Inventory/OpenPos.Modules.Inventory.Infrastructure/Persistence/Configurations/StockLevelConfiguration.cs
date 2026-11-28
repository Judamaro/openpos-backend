// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockLevel"/> to its table.</summary>
internal sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        builder.ToTable("stock_levels");
        builder.HasKey(level => new { level.BranchId, level.VariantId });
        builder.Ignore(level => level.Available);
        builder.Property(level => level.OnHand).HasColumnType("numeric(19,3)");
        builder.Property(level => level.Reserved).HasColumnType("numeric(19,3)");
        builder.Property(level => level.AvgCost).HasColumnType("numeric(19,4)");
        builder.Property(level => level.LowStockThreshold).HasColumnType("numeric(19,3)");
        builder.HasIndex(level => level.VariantId);
    }
}
