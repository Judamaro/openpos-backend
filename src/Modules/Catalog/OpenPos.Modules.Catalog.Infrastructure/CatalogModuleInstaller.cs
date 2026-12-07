// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure;

/// <summary>Installer of the Catalog module (schema <c>catalog</c>): taxes, categories, products and variants, CSV import/export and POS search.</summary>
public sealed class CatalogModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Catalog";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(CatalogDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateTaxRateCommand).Assembly);
        services.AddHandlersFromAssembly(typeof(CatalogModuleInstaller).Assembly);
        services.Configure<ScaleBarcodeOptions>(configuration.GetSection(ScaleBarcodeOptions.Section));

        services.AddScoped<ICatalogUnitOfWork, CatalogUnitOfWork>();
        services.AddScoped<ITaxRateRepository, TaxRateRepository>();
        services.AddScoped<ITaxProfileRepository, TaxProfileRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IModifierGroupRepository, ModifierGroupRepository>();
        services.AddScoped<IImportJobRepository, ImportJobRepository>();
        services.AddScoped<IImportRowStore, ImportRowStore>();
        services.AddScoped<ISkuSequence, SkuSequence>();

        services.AddScoped<IProductQueries, ProductQueries>();
        services.AddScoped<IPosQueries, PosQueries>();
        services.AddScoped<IProductImportLookups, ProductImportLookups>();
        services.AddScoped<IProductExportReader, ProductExportReader>();
        services.AddSingleton<IProductCsvCodec, ProductCsvCodec>();

        // Tax templates are a strategy: plugins register more ITaxTemplateProvider implementations.
        services.AddSingleton<ITaxTemplateProvider, CoDianTaxTemplateProvider>();

        // Public contracts (share the caller's transaction through IDbSession).
        services.AddScoped<TaxResolver>();
        services.AddScoped<ITaxResolver>(sp => sp.GetRequiredService<TaxResolver>());
        services.AddScoped<ITaxResolutionService>(sp => sp.GetRequiredService<TaxResolver>());
        services.AddScoped<ICatalogReader, CatalogReader>();
        services.AddScoped<ICatalogCursorReader, CatalogCursorReader>();
        services.AddScoped<ICatalogSnapshotReader, CatalogSnapshotReader>();

        // Inventory (F3) replaces this with the real stock query; until then the POS shows no stock figures.
        services.TryAddScoped<IStockAvailabilityQuery, NullStockAvailabilityQuery>();

        // Import jobs: the import_jobs table is the queue, polled by the worker (and run synchronously by integration tests).
        services.AddScoped<IImportJobProcessor, ImportJobProcessor>();
        services.AddScheduledJob<ImportJobsPollingJob>();

        // CAT-04 RN-3: 30-day unit sales per variant, from sale.completed / sale.voided.
        services.AddScoped<VariantSalesStatsProjector>();
        services.AddScheduledJob<VariantSalesStatsRefreshJob>();

        services.AddSingleton<IExceptionMapper, CatalogUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CatalogDbContext>("Catalog", 110, CatalogDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapTaxEndpoints();
        endpoints.MapCatalogEndpoints();
        endpoints.MapImportExportEndpoints();
        endpoints.MapPosEndpoints();
    }
}
