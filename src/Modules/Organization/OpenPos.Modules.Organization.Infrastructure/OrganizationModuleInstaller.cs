// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure;

/// <summary>Installer of the Organization module (schema <c>organization</c>): business settings, branches, registers, terminals.</summary>
public sealed class OrganizationModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Organization";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationDbContext>(OrganizationDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CompleteSetupCommand).Assembly);

        services.AddScoped<IOrganizationUnitOfWork, OrganizationUnitOfWork>();
        services.AddScoped<TerminalRevoker>();
        services.AddSingleton<IExceptionMapper, OrganizationUniqueViolationMapper>();
        services.AddScoped<IBusinessSettingsRepository, BusinessSettingsRepository>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IRegisterRepository, RegisterRepository>();
        services.AddScoped<ITerminalRepository, TerminalRepository>();
        services.AddScoped<ITicketBlockRepository, TicketBlockRepository>();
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
        services.AddScoped<ITerminalSyncStatusReader, TerminalSyncStatusReader>();
        services.AddScoped<ITicketBlockService, TicketBlockService>();
        services.AddScoped<IBranchDirectory, BranchDirectory>();
        services.AddScoped<ICurrencyCatalog, CurrencyCatalog>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(new OrganizationModuleMigrator());

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSetupEndpoints();
        endpoints.MapSettingsEndpoints();
        endpoints.MapTerminalEndpoints();
        endpoints.MapBranchAdminEndpoints();
    }
}
