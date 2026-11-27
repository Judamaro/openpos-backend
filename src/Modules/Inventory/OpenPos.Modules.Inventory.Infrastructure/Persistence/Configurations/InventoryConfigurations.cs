// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Inventory.Domain;

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> b)
    {
        b.ToTable("stock_levels");
        b.HasKey(x => new { x.BranchId, x.VariantId });
        b.Ignore(x => x.Available);
        b.Property(x => x.OnHand).HasColumnType("numeric(19,3)");
        b.Property(x => x.Reserved).HasColumnType("numeric(19,3)");
        b.Property(x => x.AvgCost).HasColumnType("numeric(19,4)");
        b.Property(x => x.LowStockThreshold).HasColumnType("numeric(19,3)");
        b.HasIndex(x => x.VariantId);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("stock_movements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasUpperSnakeConversion(30);
        b.Property(x => x.Quantity).HasColumnType("numeric(19,3)");
        b.Property(x => x.UnitCost).HasColumnType("numeric(19,4)");
        b.Property(x => x.BalanceAfter).HasColumnType("numeric(19,3)");
        b.Property(x => x.SourceType).HasMaxLength(30);
        b.Property(x => x.ReasonCode).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => new { x.BranchId, x.VariantId, x.CreatedAt, x.Id }).IsDescending(false, false, true, true);
        b.HasIndex(x => new { x.SourceType, x.SourceId });
        b.HasIndex(x => new { x.BranchId, x.Type, x.CreatedAt });
        b.ToTable(t => t.HasCheckConstraint("ck_stock_movements_quantity", "quantity <> 0"));
    }
}

internal sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> b)
    {
        b.ToTable("stock_adjustments");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.ReasonCode).IsRequired().HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.TotalValue).HasColumnType("numeric(19,4)");
        b.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        b.HasIndex(x => x.ReversesId).IsUnique().HasFilter("reverses_id IS NOT NULL");
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.AdjustmentId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class StockAdjustmentLineConfiguration : IEntityTypeConfiguration<StockAdjustmentLine>
{
    public void Configure(EntityTypeBuilder<StockAdjustmentLine> b)
    {
        b.ToTable("stock_adjustment_lines");
        b.HasKey(x => x.Id);
        b.Property(x => x.QuantityDelta).HasColumnType("numeric(19,3)");
        b.Property(x => x.UnitCost).HasColumnType("numeric(19,4)");
        b.HasIndex(x => x.AdjustmentId);
    }
}

internal sealed class AdjustmentReasonConfiguration : IEntityTypeConfiguration<AdjustmentReason>
{
    public void Configure(EntityTypeBuilder<AdjustmentReason> b)
    {
        b.ToTable("adjustment_reasons");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.Direction).HasUpperSnakeConversion(10);
        b.Property(x => x.IsActive).HasColumnName("status").HasMaxLength(20).HasConversion(v => v ? "ACTIVE" : "INACTIVE", s => s == "ACTIVE");
    }
}

internal sealed class StockAlertConfiguration : IEntityTypeConfiguration<StockAlert>
{
    public void Configure(EntityTypeBuilder<StockAlert> b)
    {
        b.ToTable("stock_alerts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Threshold).HasColumnType("numeric(19,3)");
        b.Property(x => x.OnHandAtTrigger).HasColumnType("numeric(19,3)");
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => new { x.BranchId, x.VariantId }).IsUnique().HasFilter("status = 'ACTIVE'");
        b.HasIndex(x => new { x.BranchId, x.Status });
    }
}

internal sealed class StockDiscrepancyConfiguration : IEntityTypeConfiguration<StockDiscrepancy>
{
    public void Configure(EntityTypeBuilder<StockDiscrepancy> b)
    {
        b.ToTable("stock_discrepancies");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.QuantityShort).HasColumnType("numeric(19,3)");
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.ResolutionNote).HasMaxLength(500);
        b.HasIndex(x => new { x.BranchId, x.Status });
        b.HasIndex(x => x.SaleId);
    }
}

internal sealed class InventorySettingsConfiguration : IEntityTypeConfiguration<InventorySettings>
{
    public void Configure(EntityTypeBuilder<InventorySettings> b)
    {
        b.ToTable("inventory_settings", t => t.HasCheckConstraint("ck_inventory_settings_single_row", "id = 1"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AdjustmentApprovalThreshold).HasColumnType("numeric(19,4)");
    }
}

internal sealed class AdjustmentCounterConfiguration : IEntityTypeConfiguration<AdjustmentCounterRow>
{
    public void Configure(EntityTypeBuilder<AdjustmentCounterRow> b)
    {
        b.ToTable("stock_adjustment_counters");
        b.HasKey(x => x.BranchId);
        b.Property(x => x.BranchId).ValueGeneratedNever();
    }
}
