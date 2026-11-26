// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Single place that configures Npgsql, snake_case naming and the per-schema migrations history for every module context.</summary>
public static class ModuleDbContextOptions
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string schema, DbConnection connection)
    {
        builder.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema));
        builder.UseSnakeCaseNamingConvention();
        return builder;
    }

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string schema, string connectionString)
    {
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, schema));
        builder.UseSnakeCaseNamingConvention();
        return builder;
    }
}
