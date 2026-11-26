// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Infrastructure;
using OpenPos.Modules.Platform.Application.Audit;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.Modules.Platform.Infrastructure.Jobs;
using OpenPos.Modules.Platform.Infrastructure.Persistence;
using OpenPos.Web.Modules;
using OpenPos.Web.SetupGate;

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>Installer of the Platform module (schema <c>platform</c>). Migrations of this module run first (order 0).</summary>
public sealed class PlatformModuleInstaller : IModuleInstaller
{
    public string Name => "Platform";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlatformDbContext>(PlatformDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(VerifyAuditChainQuery).Assembly);
        services.AddScoped<ISystemStateStore, SystemStateStore>();
        services.AddOptions<AssetStoreOptions>().Bind(configuration.GetSection(AssetStoreOptions.Section)).ValidateDataAnnotations();
        services.AddScoped<IAssetStore, FileSystemAssetStore>();
        services.AddSingleton<ISetupStatusProvider, SystemStateSetupStatusProvider>();
        services.AddScheduledJob<AuditChainVerificationJob>();
        services.AddScheduledJob<AuditPartitionMaintenanceJob>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<PlatformDbContext>(Name, order: 0, PlatformDbContext.SchemaName);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // Audit endpoints (SEG-01 API) arrive in phase F7.
    }
}
