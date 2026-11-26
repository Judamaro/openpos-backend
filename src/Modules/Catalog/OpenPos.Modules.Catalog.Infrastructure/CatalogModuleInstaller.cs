// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Infrastructure;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Application.Pos;
using OpenPos.Modules.Catalog.Application.Taxes;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Catalog.Infrastructure.Endpoints;
using OpenPos.Modules.Catalog.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Catalog.Infrastructure.Queries;
using OpenPos.Modules.Catalog.Infrastructure.Services;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.Web.Modules;

namespace OpenPos.Modules.Catalog.Infrastructure;

/// <summary>Installer of the Catalog module (schema <c>catalog</c>): taxes, categories, products and variants, CSV import/export and POS search.</summary>
public sealed class CatalogModuleInstaller : IModuleInstaller
{
    public string Name => "Catalog";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(CatalogDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateTaxRateCommand).Assembly);
        services.Configure<ScaleBarcodeOptions>(configuration.GetSection(ScaleBarcodeOptions.Section));

        services.AddScoped<ICatalogUnitOfWork, CatalogUnitOfWork>();
        services.AddScoped<ITaxRateRepository, TaxRateRepository>();
        services.AddScoped<ITaxProfileRepository, TaxProfileRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IImportJobRepository, ImportJobRepository>();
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

        // Inventory (F3) replaces this with the real stock query; until then the POS shows no stock figures.
        services.TryAddScoped<IStockAvailabilityQuery, NullStockAvailabilityQuery>();

        // Import jobs: the import_jobs table is the queue, polled by the worker (and run synchronously by integration tests).
        services.AddScoped<IImportJobProcessor, ImportJobProcessor>();
        services.AddScheduledJob<ImportJobsPollingJob>();

        services.AddSingleton<IExceptionMapper, CatalogUniqueViolationMapper>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CatalogDbContext>("Catalog", 110, CatalogDbContext.SchemaName);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapTaxEndpoints();
        endpoints.MapCatalogEndpoints();
        endpoints.MapImportExportEndpoints();
        endpoints.MapPosEndpoints();
    }
}
