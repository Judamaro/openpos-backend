// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockAdjustment"/> to its table.</summary>
internal sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable("stock_adjustments");
        builder.HasKey(adjustment => adjustment.Id);
        builder.Ignore(adjustment => adjustment.DomainEvents);
        builder.Property(adjustment => adjustment.Status).HasUpperSnakeConversion(20);
        builder.Property(adjustment => adjustment.ReasonCode).IsRequired().HasMaxLength(30);
        builder.Property(adjustment => adjustment.Note).HasMaxLength(500);
        builder.Property(adjustment => adjustment.TotalValue).HasColumnType("numeric(19,4)");
        builder.HasIndex(adjustment => new { adjustment.BranchId, adjustment.Number }).IsUnique();
        builder.HasIndex(adjustment => adjustment.ReversesId).IsUnique().HasFilter("reverses_id IS NOT NULL");
        builder.HasMany(adjustment => adjustment.Lines).WithOne().HasForeignKey(line => line.AdjustmentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(adjustment => adjustment.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
