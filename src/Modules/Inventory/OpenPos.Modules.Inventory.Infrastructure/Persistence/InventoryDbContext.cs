// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence;

/// <summary>DbContext of the <c>inventory</c> schema: stock levels, the append-only movement ledger, adjustments, physical counts, transfers, alerts and discrepancies.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "inventory";

    /// <summary>Gets the stock levels (one row per branch and variant).</summary>
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    /// <summary>Gets the stock held by layaways (PAG-03).</summary>
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();

    /// <summary>Gets the append-only movement ledger.</summary>
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    /// <summary>Gets the stock adjustments.</summary>
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    /// <summary>Gets the lines of the stock adjustments.</summary>
    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();

    /// <summary>Gets the adjustment reason catalog.</summary>
    public DbSet<AdjustmentReason> AdjustmentReasons => Set<AdjustmentReason>();

    /// <summary>Gets the low-stock alerts.</summary>
    public DbSet<StockAlert> StockAlerts => Set<StockAlert>();

    /// <summary>Gets the stock discrepancies.</summary>
    public DbSet<StockDiscrepancy> StockDiscrepancies => Set<StockDiscrepancy>();

    /// <summary>Gets the single-row inventory settings.</summary>
    public DbSet<InventorySettings> InventorySettings => Set<InventorySettings>();

    /// <summary>Gets the physical counts.</summary>
    public DbSet<StockCount> StockCounts => Set<StockCount>();

    /// <summary>Gets the lines of the physical counts.</summary>
    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();

    /// <summary>Gets the stock transfers between branches.</summary>
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();

    /// <summary>Gets the lines of the stock transfers.</summary>
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();

    /// <summary>Gets the counters behind the count and transfer numbers.</summary>
    internal DbSet<DocumentCounterRow> DocumentCounters => Set<DocumentCounterRow>();

    /// <summary>Gets the per-branch adjustment counters.</summary>
    internal DbSet<AdjustmentCounterRow> AdjustmentCounters => Set<AdjustmentCounterRow>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
}
