// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Migrations;

/// <summary>Migrator of one module DbContext. Creates the context with its own connection (not the request session).</summary>
/// <typeparam name="TContext">The module DbContext type.</typeparam>
/// <param name="module">Module name, used for logging and ordering.</param>
/// <param name="order">Position of the module in the migration sequence.</param>
/// <param name="schema">PostgreSQL schema owned by the module.</param>
public sealed class EfModuleMigrator<TContext>(string module, int order, string schema) : IModuleMigrator
    where TContext : ModuleDbContext
{
    /// <inheritdoc />
    public string Module { get; } = module;

    /// <inheritdoc />
    public int Order { get; } = order;

    /// <inheritdoc />
    public string Schema { get; } = schema;

    /// <inheritdoc />
    public IReadOnlyList<string> KnownMigrations
    {
        get
        {
            // Listing the compiled migrations never opens a connection, so any connection string will do.
            using var context = Create("Host=localhost;Database=openpos-design-time");
            return [.. context.Database.GetMigrations()];
        }
    }

    /// <inheritdoc />
    public async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var context = Create(connectionString);
        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var context = Create(connectionString);
        var pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
        return !pending.Any();
    }

    private TContext Create(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        ModuleDbContextOptions.Configure(builder, Schema, connectionString);
        return (TContext)Activator.CreateInstance(typeof(TContext), builder.Options, null)!;
    }
}
