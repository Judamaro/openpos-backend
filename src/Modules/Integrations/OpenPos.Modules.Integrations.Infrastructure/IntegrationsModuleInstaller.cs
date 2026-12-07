// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure;

/// <summary>Installer of the Integrations module (schema <c>integrations</c>): webhooks with signed deliveries, retries and a dead letter queue, and plugins from signed registries.</summary>
public sealed class IntegrationsModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Integrations";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IntegrationsDbContext>(IntegrationsDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateWebhookCommand).Assembly);

        services.AddOptions<IntegrationsOptions>().Bind(configuration.GetSection(IntegrationsOptions.Section));
        services.AddHostedService<SecretsKeyStartupCheck>();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();

        // Outbound calls: no redirects, a connect callback that refuses blocked addresses (SSRF, DNS rebinding), a 10 s limit per call.
        services.AddSingleton<OutboundNetworkPolicy>();
        services.AddScoped<IWebhookUrlValidator, WebhookUrlValidator>();
        services
            .AddHttpClient(OutboundHttp.ClientName, client =>
            {
                client.Timeout = Timeout.InfiniteTimeSpan; // the delivery processor applies its own 10 s limit
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"OpenPOS/{AppVersion.Version}");
            })
            .ConfigurePrimaryHttpMessageHandler(provider => OutboundHttp.CreateHandler(provider.GetRequiredService<OutboundNetworkPolicy>()));

        services.AddScoped<IWebhookRepository, WebhookRepository>();
        services.AddScoped<IWebhookDeliveryStore, WebhookDeliveryStore>();
        services.AddScoped<IWebhookQueries, WebhookQueries>();

        // API-03: plugins from signed registries. Hooks and lifecycle notices go out through the same outbound client, signed like a webhook.
        services.AddScoped<IPluginRepository, PluginRepository>();
        services.AddScoped<IPluginRegistrySourceRepository, PluginRegistrySourceRepository>();
        services.AddScoped<PluginPackageResolver>();
        services.AddSingleton<IPluginRegistryClient, PluginRegistryClient>();
        services.AddSingleton<IPluginSettingsValidator, JsonSchemaSettingsValidator>();
        services.AddSingleton<PluginCaller>();
        services.AddSingleton<IPluginHookInvoker, PluginHookInvoker>();
        services.AddScoped<IPluginLifecycleNotifier, PluginLifecycleNotifier>();

        // API-02: the fan-out runs inside the outbox transaction; the sending happens in the worker, outside any transaction.
        services.AddScoped<IOutboxEventObserver, WebhookFanOutObserver>();
        services.AddSingleton<IJitterSource, RandomJitterSource>();
        services.AddSingleton<IWebhookDeliveryProcessor, WebhookDeliveryProcessor>();
        services.AddWorkerLoop<WebhookDeliveryLoop>();
        services.AddScheduledJob<WebhookDeliveryPurgeJob>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(provider => new IntegrationsModuleMigrator(provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<IntegrationsModuleMigrator>>()));

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapWebhookEndpoints();
        endpoints.MapPluginEndpoints();
    }
}
