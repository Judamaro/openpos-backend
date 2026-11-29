// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Single place that configures Npgsql, snake_case naming and the per-schema migrations history for every module context.</summary>
public static class ModuleDbContextOptions
{
    /// <summary>Name of the migrations history table that each module keeps in its own schema.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>Configures a context over an existing connection (the request-scoped session).</summary>
    /// <param name="builder">The options builder to configure.</param>
    /// <param name="schema">PostgreSQL schema that hosts the migrations history table.</param>
    /// <param name="connection">Connection shared with Dapper and the other contexts.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string schema, DbConnection connection)
    {
        builder.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema));
        builder.UseSnakeCaseNamingConvention();
        return builder;
    }

    /// <summary>Configures a context that owns its connection (migrator, design-time factories).</summary>
    /// <param name="builder">The options builder to configure.</param>
    /// <param name="schema">PostgreSQL schema that hosts the migrations history table.</param>
    /// <param name="connectionString">Npgsql connection string.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string schema, string connectionString)
    {
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema));
        builder.UseSnakeCaseNamingConvention();
        return builder;
    }
}
