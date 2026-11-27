// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Infrastructure;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Application.Adjustments;
using OpenPos.Modules.Inventory.Application.Ledger;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.Modules.Inventory.Infrastructure.Endpoints;
using OpenPos.Modules.Inventory.Infrastructure.Persistence;
using OpenPos.Modules.Inventory.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Inventory.Infrastructure.Queries;
using OpenPos.Modules.Inventory.Infrastructure.Services;
using OpenPos.Web.Modules;

namespace OpenPos.Modules.Inventory.Infrastructure;

/// <summary>Installer of the Inventory module (schema <c>inventory</c>): stock ledger, adjustments, sale stock contract and low-stock alerts.</summary>
public sealed class InventoryModuleInstaller : IModuleInstaller
{
    public string Name => "Inventory";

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

        services.AddScoped<StockLedgerEngine>();
        services.AddScoped<AdjustmentPoster>();

        // Public contracts (share the caller's transaction through IDbSession). Replaces the null availability Catalog registers with
        // TryAdd, whatever the installer order is.
        services.AddScoped<IInventoryLedger, InventoryLedger>();
        services.RemoveAll<IStockAvailabilityQuery>();
        services.AddScoped<IStockAvailabilityQuery, StockAvailabilityQuery>();

        services.AddSingleton<IExceptionMapper, InventoryUniqueViolationMapper>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<InventoryDbContext>("Inventory", 120, InventoryDbContext.SchemaName);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapInventoryEndpoints();
}
