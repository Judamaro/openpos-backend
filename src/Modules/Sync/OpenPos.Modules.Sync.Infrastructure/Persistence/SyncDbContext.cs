// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>DbContext of the <c>sync</c> schema: the offline settings.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class SyncDbContext(DbContextOptions<SyncDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "sync";

    /// <summary>Gets the single offline settings row.</summary>
    public DbSet<SyncSettings> SyncSettings => Set<SyncSettings>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SyncDbContext).Assembly);
}
