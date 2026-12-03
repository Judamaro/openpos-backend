// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// Replaces the content of the database and of the asset store with a backup. The tables are emptied with one <c>TRUNCATE</c> and reloaded with
/// <c>COPY ... FROM STDIN (FORMAT binary)</c> in dependency order, all inside one transaction on the migrations (owner) connection, so a failure leaves the
/// database as it was. A backup made by an older version loads into the current structure column by column (migrations are additive); the sequences are
/// moved past the loaded values. The maintenance flag and <c>platform.backups</c> are never touched.
/// </summary>
/// <param name="settings">Connection strings; the restore uses the one with DDL rights.</param>
/// <param name="logger">The logger.</param>
internal sealed class DatabaseRestorer(DatabaseSettings settings, ILogger<DatabaseRestorer> logger)
{
    /// <summary>Checks that every table of the backup exists in the database with every column of the backup.</summary>
    /// <param name="manifest">The manifest of the backup.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A description of the first mismatch, or null when the backup fits.</returns>
    public async Task<string?> CheckCompatibilityAsync(BackupManifest manifest, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(settings.MigrationString);
        await connection.OpenAsync(cancellationToken);
        var catalog = await DatabaseCatalog.LoadAsync(connection, cancellationToken);
        var current = catalog.Tables.ToDictionary(table => table.Key, StringComparer.Ordinal);
        foreach (var table in manifest.Tables)
        {
            if (!current.TryGetValue($"{table.Schema}.{table.Name}", out var target))
            {
                // A table that no longer exists in this version has nothing to load into: it is skipped.
                continue;
            }

            var missing = table.Columns.Where(column => !target.Columns.Any(candidate => candidate.Name == column.Name)).Select(column => column.Name).ToList();
            if (missing.Count > 0)
            {
                return $"{table.Schema}.{table.Name} has no column(s) {string.Join(", ", missing)}";
            }
        }

        return null;
    }

    /// <summary>Restores the tables of an opened backup archive.</summary>
    /// <param name="zip">The archive.</param>
    /// <param name="manifest">Its manifest.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The number of tables and rows loaded.</returns>
    /// <exception cref="InvalidDataException">An entry does not match the checksum of the manifest.</exception>
    public async Task<(int Tables, long Rows)> RestoreTablesAsync(ZipArchive zip, BackupManifest manifest, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(settings.MigrationString);
        await connection.OpenAsync(cancellationToken);
        var catalog = await DatabaseCatalog.LoadAsync(connection, cancellationToken);
        var inBackup = manifest.Tables.ToDictionary(table => $"{table.Schema}.{table.Name}", StringComparer.Ordinal);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TruncateAsync(connection, catalog.Tables.Where(table => table.Key != "platform.system_state"), cancellationToken);
        await ExecuteAsync(connection, $"DELETE FROM platform.system_state WHERE key <> '{SystemStateKeys.MaintenanceMode}'", cancellationToken);

        var tables = 0;
        long rows = 0;
        foreach (var table in catalog.Tables)
        {
            if (!inBackup.TryGetValue(table.Key, out var dumped))
            {
                continue;
            }

            var entry = zip.GetEntry(dumped.File) ?? throw new InvalidDataException($"The backup has no entry {dumped.File}.");
            await LoadTableAsync(connection, table, dumped, entry, cancellationToken);
            tables++;
            rows += dumped.Rows;
        }

        await ResetSequencesAsync(connection, catalog, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Restored {Tables} tables and {Rows} rows", tables, rows);
        return (tables, rows);
    }

    /// <summary>Empties tables with one <c>TRUNCATE ... RESTART IDENTITY CASCADE</c> (shared with the import of an export bundle).</summary>
    /// <param name="connection">An open connection with a transaction in progress.</param>
    /// <param name="tables">The tables to empty.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the tables are empty.</returns>
    internal static async Task TruncateAsync(NpgsqlConnection connection, IEnumerable<TableInfo> tables, CancellationToken cancellationToken)
    {
        var qualified = tables.Select(table => table.Qualified).ToList();
        if (qualified.Count > 0)
        {
            await ExecuteAsync(connection, $"TRUNCATE TABLE {string.Join(", ", qualified)} RESTART IDENTITY CASCADE", cancellationToken);
        }
    }

    /// <summary>Moves every sequence of the catalog past the values that are loaded in its column.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="catalog">The catalog.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the sequences are moved.</returns>
    internal static async Task ResetSequencesAsync(NpgsqlConnection connection, DatabaseCatalog catalog, CancellationToken cancellationToken)
    {
        foreach (var sequence in catalog.Sequences)
        {
            var qualifiedSequence = $"{TableInfo.Quote(sequence.SequenceSchema)}.{TableInfo.Quote(sequence.Sequence)}";
            var max = $"(SELECT max({TableInfo.Quote(sequence.Column)}) FROM {sequence.Table.Qualified})";
            await ExecuteAsync(connection, $"SELECT setval('{qualifiedSequence}', COALESCE({max}, 1), {max} IS NOT NULL)", cancellationToken);
        }
    }

    private static async Task LoadTableAsync(NpgsqlConnection connection, TableInfo table, ManifestTable dumped, ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var source = entry.Open();
        await using var target = await connection.BeginRawBinaryCopyAsync(
            $"COPY {table.Qualified} ({TableInfo.ColumnList(dumped.Columns)}) FROM STDIN (FORMAT binary)",
            cancellationToken);
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        if (!string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), dumped.Sha256, StringComparison.Ordinal))
        {
            target.Cancel();
            throw new InvalidDataException($"The data of {dumped.Schema}.{dumped.Name} does not match the checksum of the manifest.");
        }
    }

    /// <summary>Runs a statement that returns nothing.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="sql">The statement.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the statement ran.</returns>
    internal static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
