// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure;

/// <summary>Installer of the Inventory module (schema <c>inventory</c>): stock ledger, adjustments, physical counts, branch transfers, sale stock contract and low-stock alerts.</summary>
public sealed class InventoryModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Inventory";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext>(InventoryDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateStockAdjustmentCommand).Assembly);

        services.AddScoped<InventoryStore>();
        services.AddScoped<IStockLedgerStore>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IAdjustmentRepository>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IAdjustmentReasonRepository>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IStockDiscrepancyRepository>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IStockAlertRepository>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IInventorySettingsStore>(sp => sp.GetRequiredService<InventoryStore>());
        services.AddScoped<IInventoryQueries, InventoryQueries>();
        services.AddScoped<StockDocumentStore>();
        services.AddScoped<IStockCountRepository>(sp => sp.GetRequiredService<StockDocumentStore>());
        services.AddScoped<IStockTransferRepository>(sp => sp.GetRequiredService<StockDocumentStore>());
        services.AddScoped<IStockCountQueries, StockCountQueries>();
        services.AddScoped<IStockTransferQueries, StockTransferQueries>();

        services.AddScoped<StockLedgerEngine>();
        services.AddScoped<AdjustmentPoster>();
        services.AddScoped<CountPoster>();
        services.AddScoped<TrackedVariantLoader>();
        services.AddScoped<BranchGate>();

        // Public contracts (share the caller's transaction through IDbSession). Replaces the null availability Catalog registers with
        // TryAdd, whatever the installer order is.
        services.AddScoped<IInventoryLedger, InventoryLedger>();
        services.RemoveAll<IStockAvailabilityQuery>();
        services.AddScoped<IStockAvailabilityQuery, StockAvailabilityQuery>();
        services.AddScoped<IStockAlertQuery, StockAlertQuery>();
        services.AddScoped<IStockValuationQuery, StockValuationQuery>();

        services.AddSingleton<IExceptionMapper, InventoryUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<InventoryDbContext>("Inventory", 120, InventoryDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapInventoryEndpoints();
        endpoints.MapStockCountEndpoints();
        endpoints.MapStockTransferEndpoints();
    }
}
