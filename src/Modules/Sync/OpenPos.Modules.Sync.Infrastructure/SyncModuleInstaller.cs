// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure;

/// <summary>Installer of the Sync module (schema <c>sync</c>): the offline support, starting with the signed bundle, the ticket blocks and the settings of OFF-01.</summary>
public sealed class SyncModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Sync";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SyncDbContext>(SyncDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(UpdateSyncSettingsCommand).Assembly);

        services.AddOptions<SyncOptions>().Bind(configuration.GetSection(SyncOptions.Section));
        services.AddSingleton<IBundleSigner, ConfiguredBundleSigner>();
        services.AddHostedService<SigningKeyStartupCheck>();

        services.AddScoped<SyncSettingsStore>();
        services.AddScoped<ISyncSettingsStore>(provider => provider.GetRequiredService<SyncSettingsStore>());
        services.AddScoped<ISyncSettingsReader>(provider => provider.GetRequiredService<SyncSettingsStore>());

        services.AddScoped<ISyncStore, SyncStore>();
        services.AddScoped<SyncConflictQueries>();
        services.AddScoped<ISyncConflictQueries>(provider => provider.GetRequiredService<SyncConflictQueries>());
        services.AddScoped<ISyncConflictStats>(provider => provider.GetRequiredService<SyncConflictQueries>());
        services.AddScoped<ConflictPiiRedactor>();
        services.AddHandlersFromAssembly(typeof(SyncModuleInstaller).Assembly);
        services.AddScheduledJob<ConflictPiiRetentionJob>();
        services.AddScheduledJob<SalesSyncAppliedBackfillJob>();
        services.AddScheduledJob<ArchivedContactReleaseJob>();
        services.AddScoped<OperationProcessor>();
        services.AddScoped<IBatchLock, BatchLock>();
        services.AddSingleton<PushGate>();
        services.AddScoped<IPullWatermark, PullWatermark>();
        services.AddSingleton<ISyncOperationExecutor, SyncOperationExecutor>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(new SyncModuleMigrator());

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapSyncEndpoints();
}
