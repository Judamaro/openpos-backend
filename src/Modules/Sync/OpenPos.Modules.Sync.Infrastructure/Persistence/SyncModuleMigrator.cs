// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>Applies the EF migrations of the Sync module, after Integrations in the migration order.</summary>
internal sealed class SyncModuleMigrator : IModuleMigrator
{
    /// <summary>Position of the module in the migration order.</summary>
    public const int Order = 170;

    private readonly EfModuleMigrator<SyncDbContext> _ef = new("Sync", Order, SyncDbContext.SchemaName);

    /// <inheritdoc />
    public string Module => "Sync";

    /// <inheritdoc />
    int IModuleMigrator.Order => Order;

    /// <inheritdoc />
    public string? Schema => _ef.Schema;

    /// <inheritdoc />
    public IReadOnlyList<string> KnownMigrations => _ef.KnownMigrations;

    /// <inheritdoc />
    public Task MigrateAsync(string connectionString, CancellationToken cancellationToken) => _ef.MigrateAsync(connectionString, cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) => _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
