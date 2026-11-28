// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps the per-branch adjustment counter row to its table.</summary>
internal sealed class AdjustmentCounterConfiguration : IEntityTypeConfiguration<AdjustmentCounterRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AdjustmentCounterRow> builder)
    {
        builder.ToTable("stock_adjustment_counters");
        builder.HasKey(counter => counter.BranchId);
        builder.Property(counter => counter.BranchId).ValueGeneratedNever();
    }
}
