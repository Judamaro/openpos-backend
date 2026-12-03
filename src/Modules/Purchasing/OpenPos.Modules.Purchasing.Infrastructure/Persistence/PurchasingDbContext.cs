// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence;

/// <summary>DbContext of the <c>purchasing</c> schema: suppliers, the variants they sell, purchase orders and goods receipts.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class PurchasingDbContext(DbContextOptions<PurchasingDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "purchasing";

    /// <summary>Gets the suppliers.</summary>
    public DbSet<Supplier> Suppliers => Set<Supplier>();

    /// <summary>Gets the variants each supplier sells.</summary>
    public DbSet<SupplierProduct> SupplierProducts => Set<SupplierProduct>();

    /// <summary>Gets the purchase orders.</summary>
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    /// <summary>Gets the lines of the purchase orders.</summary>
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    /// <summary>Gets the goods receipts.</summary>
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    /// <summary>Gets the lines of the goods receipts.</summary>
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();

    /// <summary>Gets the counters behind the order and receipt numbers.</summary>
    internal DbSet<DocumentCounterRow> DocumentCounters => Set<DocumentCounterRow>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PurchasingDbContext).Assembly);
}
