// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Inventory.Domain;

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence;

/// <summary>Per-branch counter behind the adjustment numbers.</summary>
internal sealed class AdjustmentCounterRow
{
    public Guid BranchId { get; set; }

    public long LastNumber { get; set; }
}

/// <summary>DbContext of the <c>inventory</c> schema: stock levels, the append-only movement ledger, adjustments, alerts and discrepancies.</summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "inventory";

    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();

    public DbSet<AdjustmentReason> AdjustmentReasons => Set<AdjustmentReason>();

    public DbSet<StockAlert> StockAlerts => Set<StockAlert>();

    public DbSet<StockDiscrepancy> StockDiscrepancies => Set<StockDiscrepancy>();

    public DbSet<InventorySettings> InventorySettings => Set<InventorySettings>();

    internal DbSet<AdjustmentCounterRow> AdjustmentCounters => Set<AdjustmentCounterRow>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
}
