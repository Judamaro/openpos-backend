// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Infrastructure;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Services;
using OpenPos.Modules.Cash.Application.Sessions;
using OpenPos.Modules.Cash.Contracts;
using OpenPos.Modules.Cash.Infrastructure.Endpoints;
using OpenPos.Modules.Cash.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Cash.Infrastructure.Queries;
using OpenPos.Modules.Cash.Infrastructure.Services;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.Web.Modules;

namespace OpenPos.Modules.Cash.Infrastructure;

/// <summary>Installer of the Cash module (schema <c>cash</c>): payment methods, cash sessions, movements, closing and the cash ledger.</summary>
public sealed class CashModuleInstaller : IModuleInstaller
{
    public string Name => "Cash";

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

        services.AddScoped<CashSessionAccess>();
        services.AddScoped<BreakdownFactory>();
        services.AddScoped<SessionViewBuilder>();
        services.AddSingleton<IZReportRenderer, ZReportRenderer>();

        // Public contracts (share the caller's transaction through IDbSession).
        services.AddScoped<ICashSessionGateway, CashSessionGateway>();
        services.AddScoped<ICashLedger, CashLedgerService>();
        services.AddScoped<IPaymentMethodCatalog, PaymentMethodCatalog>();

        // Sales (F5) replaces these null objects with its own implementations.
        services.TryAddScoped<ISalesSessionProbe, NullSalesSessionProbe>();
        services.TryAddScoped<ISalesSessionSummaryQuery, NullSalesSessionSummaryQuery>();

        services.AddSingleton<IExceptionMapper, CashUniqueViolationMapper>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CashDbContext>("Cash", 130, CashDbContext.SchemaName);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCashEndpoints();
}
