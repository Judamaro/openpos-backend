// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Persistence;

/// <summary>Applies the migrations of one module. All migrators run at startup, in <see cref="Order"/>, under a pg advisory lock.</summary>
public interface IModuleMigrator
{
    /// <summary>Gets the module name.</summary>
    string Module { get; }

    /// <summary>Lower runs first. Platform is 0; business modules use 100 and above.</summary>
    int Order { get; }

    /// <summary>Gets the PostgreSQL schema whose <c>__ef_migrations_history</c> the migrator maintains; null for seed-only migrators.</summary>
    string? Schema => null;

    /// <summary>Gets the identifiers of every migration compiled into the code, oldest first (empty for seed-only migrators). Backups compare them with the applied ones.</summary>
    IReadOnlyList<string> KnownMigrations => [];

    /// <summary>Applies the pending migrations of the module.</summary>
    /// <param name="connectionString">Database connection string.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the migrations were applied.</returns>
    Task MigrateAsync(string connectionString, CancellationToken cancellationToken);

    /// <summary>Checks whether the module has no pending migrations.</summary>
    /// <param name="connectionString">Database connection string.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>True when the schema is up to date.</returns>
    Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken);
}
