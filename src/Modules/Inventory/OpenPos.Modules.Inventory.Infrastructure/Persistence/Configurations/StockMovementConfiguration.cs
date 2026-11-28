// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockMovement"/> to its table.</summary>
internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements");
        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Type).HasUpperSnakeConversion(30);
        builder.Property(movement => movement.Quantity).HasColumnType("numeric(19,3)");
        builder.Property(movement => movement.UnitCost).HasColumnType("numeric(19,4)");
        builder.Property(movement => movement.BalanceAfter).HasColumnType("numeric(19,3)");
        builder.Property(movement => movement.SourceType).HasMaxLength(30);
        builder.Property(movement => movement.ReasonCode).HasMaxLength(30);
        builder.Property(movement => movement.Note).HasMaxLength(500);
        builder.HasIndex(movement => new { movement.BranchId, movement.VariantId, movement.CreatedAt, movement.Id }).IsDescending(false, false, true, true);
        builder.HasIndex(movement => new { movement.SourceType, movement.SourceId });
        builder.HasIndex(movement => new { movement.BranchId, movement.Type, movement.CreatedAt });
        builder.ToTable(table => table.HasCheckConstraint("ck_stock_movements_quantity", "quantity <> 0"));
    }
}
