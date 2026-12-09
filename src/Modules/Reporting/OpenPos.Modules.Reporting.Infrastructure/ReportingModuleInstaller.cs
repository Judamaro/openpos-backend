// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure;

/// <summary>Installer of the Reporting module (schema <c>reporting</c>): daily facts, sales, payments, margin and inventory valuation reports, exports, dashboard.</summary>
public sealed class ReportingModuleInstaller : IModuleInstaller
{
    /// <summary>Gets the name.</summary>
    public string Name => "Reporting";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ReportingDbContext>(ReportingDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(ReportService).Assembly);
        services.Configure<ReportingOptions>(configuration.GetSection(ReportingOptions.Section));

        services.AddScoped<IFactsStore, FactsStore>();
        services.AddScoped<IReportQueries, ReportQueries>();
        services.AddScoped<IExportJobReader, ExportJobStore>();
        services.AddScoped<ExportJobStore>();
        services.AddScoped<IncompleteDataService>();
        services.AddScoped<ReportService>();
        services.AddScoped<ReportAccess>();
        services.AddScoped<FactsRebuilder>();
        services.AddSingleton<DashboardCache>();

        // REP-02: every exportable report registers a definition the worker can rebuild by name (Cash registers its own).
        services.AddScoped<IReportDefinition>(provider => new ReportDefinition(ReportKind.Sales, provider.GetRequiredService<ReportService>(), provider.GetRequiredService<ReportAccess>()));
        services.AddScoped<IReportDefinition>(provider => new ReportDefinition(ReportKind.Payments, provider.GetRequiredService<ReportService>(), provider.GetRequiredService<ReportAccess>()));
        services.AddScoped<IReportDefinition>(provider => new ReportDefinition(ReportKind.Margin, provider.GetRequiredService<ReportService>(), provider.GetRequiredService<ReportAccess>()));
        services.AddScoped<IReportDefinition, InventoryValuationDefinition>();
        services.AddScoped<InventoryValuationService>();
        services.AddScoped<IReportExportService, ReportExportService>();
        services.AddScoped<IExportJobQueue, ExportJobQueue>();
        services.AddScoped<ExportJobProcessor>();
        services.AddScheduledJob<ExportJobsPollingJob>();
        services.AddScheduledJob<ExportExpiryJob>();
        services.AddScheduledJob<FactsVerificationJob>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<ReportingDbContext>("Reporting", 160, ReportingDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapReportingEndpoints();
}
