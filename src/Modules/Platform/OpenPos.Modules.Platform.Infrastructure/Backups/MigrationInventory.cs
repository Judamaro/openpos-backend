// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Which migrations the running code knows and which ones a database has applied, per schema.</summary>
/// <param name="migrators">Every registered module migrator.</param>
internal sealed class MigrationInventory(IEnumerable<IModuleMigrator> migrators)
{
    /// <summary>Gets the version of the running core, written to every backup.</summary>
    public static string CoreVersion { get; } =
        typeof(MigrationInventory).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
        ?? typeof(MigrationInventory).Assembly.GetName().Version?.ToString()
        ?? "unknown";

    /// <summary>Lists the migrations compiled into the code, per schema.</summary>
    /// <returns>The migrations, oldest first.</returns>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Known() =>
        migrators.Where(migrator => migrator.Schema is not null).ToDictionary(migrator => migrator.Schema!, migrator => migrator.KnownMigrations, StringComparer.Ordinal);

    /// <summary>Reads the applied migrations of the given schemas from their history tables.</summary>
    /// <param name="connection">An open connection (inside the dump snapshot when called by a backup).</param>
    /// <param name="schemas">The schemas.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The applied migrations, oldest first.</returns>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> AppliedAsync(NpgsqlConnection connection, IEnumerable<string> schemas, CancellationToken cancellationToken)
    {
        var applied = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var schema in schemas)
        {
            var ids = new List<string>();
            await using var command = new NpgsqlCommand($"SELECT migration_id FROM {TableInfo.Quote(schema)}.__ef_migrations_history ORDER BY migration_id", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                ids.Add(reader.GetString(0));
            }

            applied[schema] = ids;
        }

        return applied;
    }
}
