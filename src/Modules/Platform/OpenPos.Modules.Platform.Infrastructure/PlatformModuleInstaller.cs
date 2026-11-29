// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>Installer of the Platform module (schema <c>platform</c>): outbox, idempotency, audit trail and its API, assets, backups and restores, the full export. Migrations of this module run first (order 0).</summary>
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

        // SEG-01: audit queries, retention and archives.
        services.AddOptions<AuditOptions>().Bind(configuration.GetSection(AuditOptions.Section)).ValidateDataAnnotations();
        services.AddScoped<IAuditReader, AuditReader>();
        services.AddScoped<IReportDefinition, AuditReportDefinition>();
        services.AddScoped<AuditArchiver>();
        services.AddScheduledJob<AuditArchiveJob>();

        // SEG-02: backups and restores, maintenance mode, dashboard status.
        services.AddOptions<BackupOptions>().Bind(configuration.GetSection(BackupOptions.Section));
        services.AddHostedService<BackupKeyStartupCheck>();
        services.AddSingleton<MaintenanceMode>();
        services.AddSingleton<IMaintenanceModeProvider>(provider => provider.GetRequiredService<MaintenanceMode>());
        services.AddSingleton<IMaintenanceSwitch>(provider => provider.GetRequiredService<MaintenanceMode>());
        services.AddSingleton<MigrationInventory>();
        services.AddScoped<DatabaseDumper>();
        services.AddScoped<DatabaseRestorer>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<PlatformOperations>();
        services.AddScoped<IBackupRepository, BackupRepository>();
        services.AddScoped<IBackupHealthReader, BackupHealthReader>();
        services.AddScheduledJob<ScheduledBackupJob>();

        // OSS-05: the full export, built by the export worker of the Reporting module.
        services.AddScoped<IExportBundleDefinition, ExportAllBundleDefinition>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<PlatformDbContext>(Name, order: 0, PlatformDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAssetEndpoints();
        endpoints.MapAuditEndpoints();
        endpoints.MapBackupEndpoints();
        endpoints.MapSystemEndpoints();
    }
}
