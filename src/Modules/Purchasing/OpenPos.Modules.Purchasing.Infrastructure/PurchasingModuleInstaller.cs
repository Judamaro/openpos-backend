// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure;

/// <summary>Installer of the Purchasing module (schema <c>purchasing</c>): suppliers, the variants they sell, purchase orders and goods receipts.</summary>
public sealed class PurchasingModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Purchasing";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PurchasingDbContext>(PurchasingDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateSupplierCommand).Assembly);

        services.AddScoped<PurchasingStore>();
        services.AddScoped<ISupplierRepository>(provider => provider.GetRequiredService<PurchasingStore>());
        services.AddScoped<ISupplierProductRepository>(provider => provider.GetRequiredService<PurchasingStore>());
        services.AddScoped<IPurchaseOrderRepository>(provider => provider.GetRequiredService<PurchasingStore>());
        services.AddScoped<IGoodsReceiptRepository>(provider => provider.GetRequiredService<PurchasingStore>());
        services.AddScoped<IPurchasingUnitOfWork>(provider => provider.GetRequiredService<PurchasingStore>());
        services.AddScoped<ISupplierQueries, SupplierQueries>();
        services.AddScoped<IPurchaseOrderQueries, PurchaseOrderQueries>();
        services.AddScoped<IGoodsReceiptQueries, GoodsReceiptQueries>();

        services.AddScoped<PurchasingGate>();
        services.AddScoped<PurchasableVariantLoader>();
        services.AddScoped<UnitCostProposer>();

        services.AddSingleton<IExceptionMapper, PurchasingUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<PurchasingDbContext>("Purchasing", 145, PurchasingDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSupplierEndpoints();
        endpoints.MapPurchaseOrderEndpoints();
        endpoints.MapGoodsReceiptEndpoints();
    }
}
