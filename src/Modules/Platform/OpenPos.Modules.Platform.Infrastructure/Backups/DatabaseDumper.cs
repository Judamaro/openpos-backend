// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// Pure .NET logical dump (SEG-02 RN-2), because the hosts have no <c>pg_dump</c>. Everything is read inside one <c>REPEATABLE READ READ ONLY</c>
/// transaction, so the dump is a single consistent snapshot: every table of <see cref="DatabaseCatalog"/> in dependency order with
/// <c>COPY ... TO STDOUT (FORMAT binary)</c>, the files of the registered assets, and a manifest with the migrations, row counts and checksums.
/// </summary>
/// <param name="dataSource">Source of the dedicated dump connection.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class DatabaseDumper(NpgsqlDataSource dataSource, IClock clock, ILogger<DatabaseDumper> logger)
{
    /// <summary>Writes the dump into a ZIP archive.</summary>
    /// <param name="zip">The archive being created.</param>
    /// <param name="assetsRoot">The root folder of the asset store.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The manifest, which has also been written to the archive.</returns>
    public async Task<BackupManifest> WriteAsync(ZipArchive zip, string assetsRoot, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY", cancellationToken);
        try
        {
            var createdAt = clock.UtcNow;
            var catalog = await DatabaseCatalog.LoadAsync(connection, cancellationToken);
            var applied = await MigrationInventory.AppliedAsync(connection, catalog.Schemas, cancellationToken);
            var tables = new List<ManifestTable>();
            foreach (var table in catalog.Tables)
            {
                tables.Add(await DumpTableAsync(connection, zip, table, cancellationToken));
            }

            var assets = await DumpAssetsAsync(connection, zip, assetsRoot, cancellationToken);
            await ExecuteAsync(connection, "COMMIT", cancellationToken);

            var manifest = new BackupManifest(BackupManifest.CurrentFormatVersion, createdAt, MigrationInventory.CoreVersion, applied, tables, assets);
            var entry = zip.CreateEntry(BackupManifest.EntryName, CompressionLevel.Optimal);
            await using (var stream = entry.Open())
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes(manifest.ToJson()), cancellationToken);
            }

            return manifest;
        }
        catch
        {
            // The caller logs the original failure. The connection may already be closed (that is often the failure itself), so the rollback is
            // best effort and must never replace the original exception.
            if (connection.State == ConnectionState.Open)
            {
                try
                {
                    await ExecuteAsync(connection, "ROLLBACK", CancellationToken.None);
                }
                catch (Exception rollbackException)
                {
                    logger.LogWarning(rollbackException, "Rolling back the backup snapshot failed; the original error is rethrown");
                }
            }

            throw;
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<ManifestTable> DumpTableAsync(NpgsqlConnection connection, ZipArchive zip, TableInfo table, CancellationToken cancellationToken)
    {
        long rows;
        await using (var count = new NpgsqlCommand($"SELECT count(*) FROM {table.Qualified}{table.DumpFilter}", connection))
        {
            rows = (long)(await count.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }

        var entryName = $"data/{table.Key}.bin";
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long bytes = 0;
        await using (var target = entry.Open())
        await using (var source = await connection.BeginRawBinaryCopyAsync(
            $"COPY (SELECT {TableInfo.ColumnList(table.Columns)} FROM {table.Qualified}{table.DumpFilter}) TO STDOUT (FORMAT binary)",
            cancellationToken))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                bytes += read;
            }
        }

        return new ManifestTable(table.Schema, table.Name, entryName, rows, bytes, Convert.ToHexStringLower(hash.GetHashAndReset()), table.Columns);
    }

    private async Task<IReadOnlyList<ManifestAsset>> DumpAssetsAsync(NpgsqlConnection connection, ZipArchive zip, string assetsRoot, CancellationToken cancellationToken)
    {
        var registered = new List<(Guid Id, string Path)>();
        await using (var command = new NpgsqlCommand("SELECT id, path FROM platform.assets ORDER BY created_at, id", connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                registered.Add((reader.GetGuid(0), reader.GetString(1)));
            }
        }

        var root = Path.GetFullPath(assetsRoot);
        var assets = new List<ManifestAsset>();
        foreach (var (id, relative) in registered)
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root, StringComparison.Ordinal) || !File.Exists(full))
            {
                // A registered asset whose bytes are gone (deleted after the snapshot) cannot be backed up; the registry row still is.
                logger.LogWarning("Asset {AssetId} has no file at {Path}; it is not part of the backup", id, relative);
                continue;
            }

            var entry = zip.CreateEntry("assets/" + relative.Replace('\\', '/'), CompressionLevel.Optimal);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long size = 0;
            await using (var source = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var target = entry.Open())
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    size += read;
                }
            }

            assets.Add(new ManifestAsset(id, relative.Replace('\\', '/'), size, Convert.ToHexStringLower(hash.GetHashAndReset())));
        }

        return assets;
    }
}
