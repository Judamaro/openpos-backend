// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure;

/// <summary>Installer of the Cash module (schema <c>cash</c>): payment methods, cash sessions, movements, closing and the cash ledger.</summary>
public sealed class CashModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Cash";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CashDbContext>(CashDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(OpenCashSessionCommand).Assembly);

        services.AddScoped<CashStore>();
        services.AddScoped<ICashSessionRepository>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<ICashLedgerStore>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<IMovementRepository>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<IPaymentMethodRepository>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<IRegisterCashSettingsRepository>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<ICashUnitOfWork>(sp => sp.GetRequiredService<CashStore>());
        services.AddScoped<ICashQueries, CashQueries>();
        services.AddScoped<ICashDashboardQuery, CashDashboardQuery>();

        // REP-02: the export worker rebuilds the CAJ-03 reports by name.
        services.AddScoped<CashReportHandlers>();
        services.AddScoped<IReportDefinition>(provider => new CashReportDefinition("cash-differences", provider.GetRequiredService<CashReportHandlers>()));
        services.AddScoped<IReportDefinition>(provider => new CashReportDefinition("cash-differences-by-cashier", provider.GetRequiredService<CashReportHandlers>()));

        services.AddScoped<CashSessionAccess>();
        services.AddScoped<BreakdownFactory>();
        services.AddScoped<SessionViewBuilder>();
        services.AddSingleton<IZReportRenderer, ZReportRenderer>();

        // Public contracts (share the caller's transaction through IDbSession).
        services.AddScoped<ICashSessionGateway, CashSessionGateway>();
        services.AddScoped<ICashSessionProbe, CashSessionProbe>();
        services.AddScoped<ICashSessionDirectory, CashSessionDirectory>();
        services.AddScoped<ICashLedger, CashLedgerService>();
        services.AddScoped<ICashSyncApplier, CashSyncApplier>();
        services.AddScoped<IPaymentMethodCatalog, PaymentMethodCatalog>();

        // Sales (F5) replaces these null objects with its own implementations.
        services.TryAddScoped<ISalesSessionProbe, NullSalesSessionProbe>();
        services.TryAddScoped<ISalesSessionSummaryQuery, NullSalesSessionSummaryQuery>();

        services.AddSingleton<IExceptionMapper, CashUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CashDbContext>("Cash", 130, CashDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCashEndpoints();
}
