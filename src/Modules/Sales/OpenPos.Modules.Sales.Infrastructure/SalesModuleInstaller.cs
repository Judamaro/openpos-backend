// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure;

/// <summary>Installer of the Sales module (schema <c>sales</c>): the cart, discounts and the pricing engine (F5a); payments and receipts arrive with F5b.</summary>
public sealed class SalesModuleInstaller : IModuleInstaller
{
    /// <summary>Gets the name.</summary>
    public string Name => "Sales";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SalesDbContext>(SalesDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateSaleCommand).Assembly);

        services.AddScoped<SalesStore>();
        services.AddScoped<ISaleRepository>(sp => sp.GetRequiredService<SalesStore>());
        services.AddScoped<ISalesUnitOfWork>(sp => sp.GetRequiredService<SalesStore>());
        services.AddScoped<IDiscountReasonRepository>(sp => sp.GetRequiredService<SalesStore>());
        services.AddScoped<IVoidReasonRepository>(sp => sp.GetRequiredService<SalesStore>());
        services.AddScoped<IPrinterRepository, PrinterStore>();
        services.AddScoped<IPrintTemplateRepository, PrintTemplateStore>();
        services.AddScoped<ISalesQueries, SalesQueries>();
        services.AddScoped<SaleFactReader>();
        services.AddScoped<ISalesFactsSource, SalesFactsSource>();
        services.AddScoped<ICustomerSalesQuery, CustomerSalesQuery>();
        services.AddScoped<ISaleCustomerReassignment, SaleCustomerReassignment>();
        services.AddSingleton<IReceiptRenderingService, ReceiptRenderingService>();
        services.TryAddScoped<IFiscalVoidHook, NoOpFiscalVoidHook>();

        services.AddScoped<VariantResolver>();
        services.AddScoped<LineSpecFactory>();
        services.AddScoped<ModifierResolver>();
        services.AddScoped<PricingSettingsProvider>();
        services.AddScoped<SaleAccess>();
        services.AddScoped<SaleViewBuilder>();
        services.AddScoped<DiscountLimitPolicy>();
        services.AddScoped<SaleLocker>();
        services.AddScoped<PaymentResolver>();
        services.AddScoped<SaleCompletionSupport>();
        services.AddScoped<ISalesSettingsStore, SalesSettingsStore>();
        services.AddScoped<ICouponRepository, CouponStore>();
        services.AddScoped<SaleMarketingSettlement>();
        services.AddScoped<ISaleSyncApplier, SaleSyncApplier>();
        services.AddScoped<ISaleSyncMarker, SaleSyncMarker>();
        services.AddScoped<ReceiptBuilder>();
        services.AddScoped<ReceiptRenderer>();

        // The real probe replaces the null object of Cash, whichever installer runs first.
        services.AddScoped<SalesSessionProbe>();
        services.RemoveAll<ISalesSessionProbe>();
        services.AddScoped<ISalesSessionProbe>(sp => sp.GetRequiredService<SalesSessionProbe>());

        // The real session summary replaces the null object of Cash (Z report, CAJ-03).
        services.RemoveAll<ISalesSessionSummaryQuery>();
        services.AddScoped<ISalesSessionSummaryQuery, SalesSessionSummaryQuery>();

        services.AddScheduledJob<DraftPurgeJob>();
        services.AddSingleton<IExceptionMapper, SalesUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<SalesDbContext>("Sales", 150, SalesDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapSalesEndpoints();
}
