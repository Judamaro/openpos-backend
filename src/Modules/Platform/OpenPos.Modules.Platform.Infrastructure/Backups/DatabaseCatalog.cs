// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// What a backup covers: every table of every OpenPOS schema (a schema is an OpenPOS schema when it has an <c>__ef_migrations_history</c> table), in
/// foreign-key dependency order, except the migration history tables and <c>platform.backups</c>. Partitions are not listed, their parent is.
/// </summary>
internal sealed class DatabaseCatalog
{
    private const string HistoryTable = "__ef_migrations_history";
    private static readonly HashSet<string> ExcludedTables = new(StringComparer.Ordinal) { "platform.backups" };

    private DatabaseCatalog(IReadOnlyList<string> schemas, IReadOnlyList<TableInfo> tables, IReadOnlyList<SequenceInfo> sequences)
    {
        Schemas = schemas;
        Tables = tables;
        Sequences = sequences;
    }

    /// <summary>Gets the OpenPOS schemas.</summary>
    public IReadOnlyList<string> Schemas { get; }

    /// <summary>Gets the tables, parents before children.</summary>
    public IReadOnlyList<TableInfo> Tables { get; }

    /// <summary>Gets the sequences that feed table columns.</summary>
    public IReadOnlyList<SequenceInfo> Sequences { get; }

    /// <summary>Reads the catalog. On a connection inside a repeatable-read transaction this is also the first statement that fixes the snapshot.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The catalog.</returns>
    public static async Task<DatabaseCatalog> LoadAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var schemas = new List<string>();
        await using (var command = new NpgsqlCommand(
            "SELECT n.nspname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relname = @history AND c.relkind = 'r' ORDER BY n.nspname",
            connection))
        {
            command.Parameters.AddWithValue("history", HistoryTable);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                schemas.Add(reader.GetString(0));
            }
        }

        var tables = new Dictionary<long, (string Schema, string Name)>();
        await using (var command = new NpgsqlCommand(
            """
            SELECT c.oid::bigint, n.nspname, c.relname
              FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE n.nspname = ANY(@schemas) AND c.relkind IN ('r', 'p') AND NOT c.relispartition AND c.relname <> @history
            """,
            connection))
        {
            command.Parameters.AddWithValue("schemas", schemas.ToArray());
            command.Parameters.AddWithValue("history", HistoryTable);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = $"{reader.GetString(1)}.{reader.GetString(2)}";
                if (!ExcludedTables.Contains(key))
                {
                    tables[reader.GetInt64(0)] = (reader.GetString(1), reader.GetString(2));
                }
            }
        }

        var columns = tables.Keys.ToDictionary(oid => oid, _ => new List<ManifestColumn>());
        await using (var command = new NpgsqlCommand(
            """
            SELECT a.attrelid::bigint, a.attname, format_type(a.atttypid, a.atttypmod)
              FROM pg_attribute a
             WHERE a.attrelid::bigint = ANY(@oids) AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = ''
             ORDER BY a.attrelid, a.attnum
            """,
            connection))
        {
            command.Parameters.AddWithValue("oids", tables.Keys.ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                columns[reader.GetInt64(0)].Add(new ManifestColumn(reader.GetString(1), reader.GetString(2)));
            }
        }

        var edges = new List<(long Child, long Parent)>();
        await using (var command = new NpgsqlCommand("SELECT conrelid::bigint, confrelid::bigint FROM pg_constraint WHERE contype = 'f'", connection))
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                edges.Add((reader.GetInt64(0), reader.GetInt64(1)));
            }
        }

        var infos = tables.ToDictionary(pair => pair.Key, pair => new TableInfo(pair.Value.Schema, pair.Value.Name, columns[pair.Key]));
        var ordered = Sort(infos, edges);

        var byOid = infos;
        var sequences = new List<SequenceInfo>();
        await using (var command = new NpgsqlCommand(
            """
            SELECT sn.nspname, s.relname, t.oid::bigint, a.attname
              FROM pg_class s
              JOIN pg_namespace sn ON sn.oid = s.relnamespace
              JOIN pg_depend d ON d.objid = s.oid AND d.deptype IN ('a', 'i')
                              AND d.classid = 'pg_class'::regclass AND d.refclassid = 'pg_class'::regclass
              JOIN pg_class t ON t.oid = d.refobjid
              JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = d.refobjsubid
             WHERE s.relkind = 'S'
            """,
            connection))
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (byOid.TryGetValue(reader.GetInt64(2), out var table))
                {
                    sequences.Add(new SequenceInfo(reader.GetString(0), reader.GetString(1), table, reader.GetString(3)));
                }
            }
        }

        return new DatabaseCatalog(schemas, ordered, sequences);
    }

    private static List<TableInfo> Sort(Dictionary<long, TableInfo> tables, List<(long Child, long Parent)> edges)
    {
        var dependsOn = tables.Keys.ToDictionary(oid => oid, _ => new HashSet<long>());
        foreach (var (child, parent) in edges)
        {
            if (child != parent && tables.ContainsKey(child) && tables.ContainsKey(parent))
            {
                dependsOn[child].Add(parent);
            }
        }

        var ordered = new List<TableInfo>();
        var placed = new HashSet<long>();
        var remaining = tables.Keys.OrderBy(oid => tables[oid].Key, StringComparer.Ordinal).ToList();
        while (remaining.Count > 0)
        {
            var ready = remaining.Where(oid => dependsOn[oid].All(placed.Contains)).ToList();
            if (ready.Count == 0)
            {
                // A foreign-key cycle: load the rest by name; the constraints are checked at the end of each statement anyway.
                ready = [remaining[0]];
            }

            foreach (var oid in ready)
            {
                ordered.Add(tables[oid]);
                placed.Add(oid);
                remaining.Remove(oid);
            }
        }

        return ordered;
    }
}
