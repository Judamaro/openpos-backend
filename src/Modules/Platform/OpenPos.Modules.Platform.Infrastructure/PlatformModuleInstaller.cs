// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>Installer of the Platform module (schema <c>platform</c>). Migrations of this module run first (order 0).</summary>
public sealed class PlatformModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Platform";

    /// <inheritdoc />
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

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<PlatformDbContext>(Name, order: 0, PlatformDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // Audit endpoints (SEG-01 API) arrive in phase F7.
    }
}
