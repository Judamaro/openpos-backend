// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure;
using OpenPos.Modules.Organization.Application.Abstractions;
using OpenPos.Modules.Organization.Application.Services;
using OpenPos.Modules.Organization.Application.Setup;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Infrastructure.Endpoints;
using OpenPos.Modules.Organization.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Organization.Infrastructure.Seed;
using OpenPos.Modules.Organization.Infrastructure.Services;
using OpenPos.Web.Modules;

namespace OpenPos.Modules.Organization.Infrastructure;

/// <summary>Installer of the Organization module (schema <c>organization</c>): business settings, branches, registers, terminals.</summary>
public sealed class OrganizationModuleInstaller : IModuleInstaller
{
    public string Name => "Organization";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationDbContext>(OrganizationDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CompleteSetupCommand).Assembly);

        services.AddScoped<IOrganizationUnitOfWork, OrganizationUnitOfWork>();
        services.AddScoped<IBusinessSettingsRepository, BusinessSettingsRepository>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IRegisterRepository, RegisterRepository>();
        services.AddScoped<ITerminalRepository, TerminalRepository>();
        services.AddScoped<IPairingCodeRepository, PairingCodeRepository>();
        services.AddScoped<ICurrencyRepository, CurrencyRepository>();
        services.AddSingleton<ILogoProcessor, SkiaLogoProcessor>();

        // Fiscal plugins register their own ITaxIdValidator with a higher priority.
        services.AddSingleton<ITaxIdValidator, ColombiaTaxIdValidator>();
        services.AddSingleton<ITaxIdValidator, PassThroughTaxIdValidator>();

        // Public contracts (share the caller's transaction through IDbSession).
        services.AddScoped<IBusinessSettingsReader, BusinessSettingsReader>();
        services.AddScoped<ICurrencyLock, CurrencyLock>();
        services.AddScoped<ITicketNumberAllocator, TicketNumberAllocator>();
        services.AddScoped<ITerminalDirectory, TerminalDirectory>();
        services.AddScoped<IBranchDirectory, BranchDirectory>();
        services.AddScoped<ICurrencyCatalog, CurrencyCatalog>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(new OrganizationModuleMigrator());

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSetupEndpoints();
        endpoints.MapSettingsEndpoints();
        endpoints.MapTerminalEndpoints();
    }
}
