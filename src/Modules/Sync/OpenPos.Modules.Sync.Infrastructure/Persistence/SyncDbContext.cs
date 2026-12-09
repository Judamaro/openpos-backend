// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>DbContext of the <c>sync</c> schema: the offline settings, the processed operations, the id aliases and the conflicts.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class SyncDbContext(DbContextOptions<SyncDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "sync";

    /// <summary>Gets the single offline settings row.</summary>
    public DbSet<SyncSettings> SyncSettings => Set<SyncSettings>();

    /// <summary>Gets the operations already processed.</summary>
    public DbSet<SyncOperation> Operations => Set<SyncOperation>();

    /// <summary>Gets the id aliases.</summary>
    public DbSet<SyncIdAlias> Aliases => Set<SyncIdAlias>();

    /// <summary>Gets the conflicts.</summary>
    public DbSet<SyncConflict> Conflicts => Set<SyncConflict>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SyncDbContext).Assembly);
}
