// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence;

/// <summary>Applies the EF migrations of the module and then seeds the default plugin registry from <c>Integrations:Plugins:DefaultRegistry</c>, when one is configured.</summary>
/// <param name="configuration">The configuration.</param>
/// <param name="logger">The logger; an invalid key set is reported here instead of failing the migration.</param>
internal sealed class IntegrationsModuleMigrator(IConfiguration configuration, ILogger<IntegrationsModuleMigrator> logger) : IModuleMigrator
{
    /// <summary>Position of the module in the migration order.</summary>
    public const int Order = 165;

    private readonly EfModuleMigrator<IntegrationsDbContext> _ef = new("Integrations", Order, IntegrationsDbContext.SchemaName);

    /// <inheritdoc />
    public string Module => "Integrations";

    /// <inheritdoc />
    int IModuleMigrator.Order => Order;

    /// <inheritdoc />
    public string? Schema => _ef.Schema;

    /// <inheritdoc />
    public IReadOnlyList<string> KnownMigrations => _ef.KnownMigrations;

    /// <inheritdoc />
    public async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await _ef.MigrateAsync(connectionString, cancellationToken);
        var options = new IntegrationsOptions();
        configuration.GetSection(IntegrationsOptions.Section).Bind(options);
        var registry = options.Plugins.DefaultRegistry;
        if (string.IsNullOrWhiteSpace(registry.Url))
        {
            return;
        }

        var url = registry.Url.Trim();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var seeded = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM integrations.plugin_registry_sources WHERE url = @url)",
                new { url },
                cancellationToken: cancellationToken));
        if (seeded)
        {
            // Seeding is insert-only: the configured keys are not used, so they cannot block the migration (or the steps after it).
            return;
        }

        // A partial key set could never be repaired by a corrected configuration once inserted, so the registry is not seeded at all. The migration
        // still succeeds: it also runs on startup and before and during a restore, which a seed of the default registry must never block.
        var rejected = registry.TrustedKeys.Count(key => !PluginSignature.IsValidPublicKey(key));
        if (rejected > 0)
        {
            logger.LogError(
                "Integrations:Plugins:DefaultRegistry:TrustedKeys has {Rejected} entries that are not a single ECDSA P-256 PUBLIC KEY PEM; the default registry {Url} was not seeded. Fix the configuration and run the migration again.",
                rejected,
                url);
            return;
        }

        var keys = registry.TrustedKeys.ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        await connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO integrations.plugin_registry_sources (id, name, url, trusted_keys, enabled, created_at, updated_at, version)
                SELECT @id, @name, @url, @keys, true, now(), now(), 1
                WHERE NOT EXISTS (SELECT 1 FROM integrations.plugin_registry_sources WHERE url = @url)
                """,
                new { id = Guid.CreateVersion7(), name = string.IsNullOrWhiteSpace(registry.Name) ? "Default registry" : registry.Name.Trim(), url, keys },
                cancellationToken: cancellationToken));
    }

    /// <inheritdoc />
    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) =>
        _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
