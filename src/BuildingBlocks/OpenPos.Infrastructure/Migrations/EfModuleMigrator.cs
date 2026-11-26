// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Infrastructure.Migrations;

/// <summary>Migrator of one module DbContext. Creates the context with its own connection (not the request session).</summary>
public sealed class EfModuleMigrator<TContext>(string module, int order, string schema) : IModuleMigrator
    where TContext : ModuleDbContext
{
    public string Module { get; } = module;

    public int Order { get; } = order;

    public async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var context = Create(connectionString);
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var context = Create(connectionString);
        var pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
        return !pending.Any();
    }

    private TContext Create(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        ModuleDbContextOptions.Configure(builder, schema, connectionString);
        return (TContext)Activator.CreateInstance(typeof(TContext), builder.Options, null)!;
    }
}
