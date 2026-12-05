// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence;

/// <summary>DbContext of the <c>integrations</c> schema: webhook subscriptions, their deliveries and attempts, plugins and registry sources.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class IntegrationsDbContext(DbContextOptions<IntegrationsDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "integrations";

    /// <summary>Gets the webhook subscriptions.</summary>
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();

    /// <summary>Gets the installed plugins (and the uninstalled ones that kept their settings).</summary>
    public DbSet<Plugin> Plugins => Set<Plugin>();

    /// <summary>Gets the registries plugins are installed from.</summary>
    public DbSet<PluginRegistrySource> PluginRegistrySources => Set<PluginRegistrySource>();

    /// <summary>Gets the deliveries of events to the subscriptions (written with SQL by the fan-out and the delivery worker).</summary>
    internal DbSet<WebhookDeliveryRow> WebhookDeliveries => Set<WebhookDeliveryRow>();

    /// <summary>Gets the attempts made to send the deliveries.</summary>
    internal DbSet<WebhookDeliveryAttemptRow> WebhookDeliveryAttempts => Set<WebhookDeliveryAttemptRow>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IntegrationsDbContext).Assembly);
}
