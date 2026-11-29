// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Seed;

/// <summary>Applies the EF migrations of the module and then its seed data. Runs after Organization (order 101).</summary>
internal sealed class IdentityModuleMigrator : IModuleMigrator
{
    /// <summary>Position of the module in the migration order.</summary>
    public const int Order = 101;

    private readonly EfModuleMigrator<IdentityDbContext> _ef = new("Identity", Order, IdentityDbContext.SchemaName);

    /// <inheritdoc />
    public string Module => "Identity";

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
        await IdentitySeeder.SeedAsync(connectionString, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) =>
        _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
