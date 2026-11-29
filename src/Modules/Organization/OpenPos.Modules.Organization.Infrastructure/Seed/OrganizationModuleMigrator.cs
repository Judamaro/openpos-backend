// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Seed;

/// <summary>Applies the EF migrations of the module and then its reference data.</summary>
internal sealed class OrganizationModuleMigrator : IModuleMigrator
{
    private readonly EfModuleMigrator<OrganizationDbContext> _ef = new("Organization", Order, OrganizationDbContext.SchemaName);

    /// <summary>Position of the module in the migration sequence.</summary>
    public const int Order = 100;

    /// <inheritdoc />
    public string Module => "Organization";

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
        await OrganizationSeeder.SeedAsync(connectionString, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) =>
        _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
