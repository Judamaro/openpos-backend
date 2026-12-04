// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockCountLine"/> to its table.</summary>
internal sealed class StockCountLineConfiguration : IEntityTypeConfiguration<StockCountLine>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockCountLine> builder)
    {
        builder.ToTable("stock_count_lines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever(); // lines added to a tracked aggregate must be inserted, not updated
        builder.Property(line => line.ExpectedQuantity).HasColumnType("numeric(19,3)");
        builder.Property(line => line.CountedQuantity).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitCostAtPost).HasColumnType("numeric(19,4)");
        builder.Property(line => line.Difference).HasColumnType("numeric(19,3)");
        builder.Ignore(line => line.EffectiveDifference);
        builder.HasIndex(line => new { line.CountId, line.VariantId }).IsUnique();
        builder.HasIndex(line => new { line.CountId, line.LineNo }).IsUnique();
    }
}
