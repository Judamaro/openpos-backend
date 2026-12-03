// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Export;

/// <summary>
/// The full data export (OSS-05), built by the export worker. One consistent snapshot (<c>REPEATABLE READ</c>) yields a ZIP with:
/// <c>data/{schema}.{table}.csv</c> for every business entity (the column names are the stable English headers, UUIDs stay as they are),
/// <c>schema.json</c> (columns per entity), <c>manifest.json</c> (<c>format_version</c> 1, <c>generated_at</c>, <c>core_version</c>, <c>schema_version</c> (the applied migrations), <c>counts</c>, SHA-256 of every file) and
/// <c>assets/</c>. Secrets never leave: tables of sessions, tokens, attempts, idempotency, outbox, inbox and the audit chain are skipped, and any column whose
/// name contains <c>hash</c>, <c>secret</c>, <c>salt</c>, <c>password</c> or <c>token</c> is dropped. With a password the ZIP is encrypted with AES-256-GCM
/// (<see cref="ChunkedAesGcm"/>; the key derives from the password with PBKDF2, the salt and iterations are in the file header).
/// </summary>
/// <param name="dataSource">Source of the snapshot connection.</param>
/// <param name="assetOptions">The asset store options.</param>
/// <param name="clock">The clock.</param>
internal sealed class ExportAllBundleDefinition(NpgsqlDataSource dataSource, IOptions<AssetStoreOptions> assetOptions, IClock clock) : IExportBundleDefinition
{
    /// <summary>Tables that are never exported (sessions, tokens, attempts, idempotency, rate limit counters, outbox, inbox, the audit chain and system state); an import never loads them either.</summary>
    internal static readonly IReadOnlySet<string> SkippedTables = new HashSet<string>(StringComparer.Ordinal)
    {
        "platform.idempotency_keys",
        "platform.rate_limit_counters",
        "platform.outbox",
        "platform.inbox",
        "platform.audit_log",
        "platform.audit_archives",
        "platform.system_state",
        "platform.backups",
        "platform.backup_settings",
        "identity.auth_sessions",
        "identity.override_tokens",
        "identity.login_attempts",
        "identity.pin_attempts",
        "organization.terminal_pairing_codes",
    };

    private static readonly Regex SecretColumn = new("hash|secret|salt|password|token", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };

    /// <inheritdoc />
    public string Name => ExportAllBundle.Name;

    /// <summary>Tells whether a column is a secret (or a hash of one) that must never be exported.</summary>
    /// <param name="column">The column name.</param>
    /// <returns>True when the column is excluded.</returns>
    public static bool IsSecretColumn(string column) => SecretColumn.IsMatch(column);

    /// <inheritdoc />
    public async Task<ExportBundle> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var parameters = ExportAllParameters.FromJson(parametersJson);
        using var zipBuffer = new MemoryStream();
        int records;
        using (var zip = new ZipArchive(zipBuffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            records = await WriteZipAsync(zip, cancellationToken);
        }

        var stamp = clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        if (!parameters.Encrypted)
        {
            return new ExportBundle(new ExportedFile(zipBuffer.ToArray(), "application/zip", $"openpos-export-{stamp}.zip"), records);
        }

        var salt = Convert.FromBase64String(parameters.Salt ?? throw new InvalidOperationException("Encrypted export without salt."));
        var key = Convert.FromBase64String(parameters.Key ?? throw new InvalidOperationException("Encrypted export without key."));
        zipBuffer.Position = 0;
        using var encrypted = new MemoryStream();
        await ChunkedAesGcm.EncryptAsync(zipBuffer, encrypted, key, new KdfParameters(parameters.Iterations, salt), cancellationToken);
        return new ExportBundle(new ExportedFile(encrypted.ToArray(), "application/octet-stream", $"openpos-export-{stamp}.zip.enc"), records);
    }

    private async Task<int> WriteZipAsync(ZipArchive zip, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY", cancellationToken);
        await ExecuteAsync(connection, "SET LOCAL TIME ZONE 'UTC'", cancellationToken);
        await ExecuteAsync(connection, "SET LOCAL DateStyle = 'ISO, YMD'", cancellationToken);
        try
        {
            var catalog = await DatabaseCatalog.LoadAsync(connection, cancellationToken);
            var nullability = await LoadNullabilityAsync(connection, catalog.Schemas, cancellationToken);
            var schemaVersion = await MigrationInventory.AppliedAsync(connection, catalog.Schemas, cancellationToken);
            var files = new List<BundleFile>();
            var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
            var entities = new SortedDictionary<string, object>(StringComparer.Ordinal);
            long records = 0;
            foreach (var table in catalog.Tables.Where(candidate => !SkippedTables.Contains(candidate.Key)))
            {
                var columns = table.Columns.Where(column => !IsSecretColumn(column.Name)).ToList();
                if (columns.Count == 0)
                {
                    continue;
                }

                await using var countCommand = new NpgsqlCommand($"SELECT count(*) FROM {table.Qualified}", connection);
                var rows = (long)(await countCommand.ExecuteScalarAsync(cancellationToken) ?? 0L);
                var path = $"data/{table.Key}.csv";
                var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long bytes = 0;
                await using (var target = entry.Open())
                using (var reader = await connection.BeginTextExportAsync(
                    $"COPY (SELECT {TableInfo.ColumnList(columns)} FROM {table.Qualified}) TO STDOUT (FORMAT csv, HEADER true)",
                    cancellationToken))
                {
                    var buffer = new char[16384];
                    int read;
                    while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        var chunk = Encoding.UTF8.GetBytes(buffer, 0, read);
                        hash.AppendData(chunk);
                        await target.WriteAsync(chunk, cancellationToken);
                        bytes += chunk.Length;
                    }
                }

                counts[table.Key] = rows;
                records += rows;
                files.Add(new BundleFile(path, table.Key, rows, bytes, Convert.ToHexStringLower(hash.GetHashAndReset())));
                entities[table.Key] = new
                {
                    columns = columns.Select(column => new { name = column.Name, type = column.Type, nullable = nullability.GetValueOrDefault($"{table.Key}.{column.Name}", true) }),
                };
            }

            files.AddRange(await WriteAssetsAsync(connection, zip, cancellationToken));
            await ExecuteAsync(connection, "COMMIT", cancellationToken);

            await WriteJsonAsync(zip, "schema.json", new { format_version = ExportAllBundle.FormatVersion, entities }, cancellationToken);
            await WriteJsonAsync(
                zip,
                "manifest.json",
                new
                {
                    format_version = ExportAllBundle.FormatVersion,
                    generated_at = clock.UtcNow,
                    core_version = AppVersion.Informational,
                    schema_version = schemaVersion,
                    counts,
                    files,
                },
                cancellationToken);
            return (int)Math.Min(records, int.MaxValue);
        }
        catch
        {
            await ExecuteAsync(connection, "ROLLBACK", CancellationToken.None);
            throw;
        }
    }

    private async Task<List<BundleFile>> WriteAssetsAsync(NpgsqlConnection connection, ZipArchive zip, CancellationToken cancellationToken)
    {
        var registered = new List<string>();
        await using (var command = new NpgsqlCommand("SELECT path FROM platform.assets ORDER BY created_at, id", connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                registered.Add(reader.GetString(0));
            }
        }

        var root = Path.GetFullPath(assetOptions.Value.Path);
        var files = new List<BundleFile>();
        foreach (var relative in registered)
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root, StringComparison.Ordinal) || !File.Exists(full))
            {
                continue;
            }

            var path = "assets/" + relative.Replace('\\', '/');
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long bytes = 0;
            await using (var source = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var target = entry.Open())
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

            files.Add(new BundleFile(path, null, null, bytes, Convert.ToHexStringLower(hash.GetHashAndReset())));
        }

        return files;
    }

    private static async Task<Dictionary<string, bool>> LoadNullabilityAsync(NpgsqlConnection connection, IReadOnlyList<string> schemas, CancellationToken cancellationToken)
    {
        var nullable = new Dictionary<string, bool>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(
            "SELECT table_schema, table_name, column_name, is_nullable FROM information_schema.columns WHERE table_schema = ANY(@schemas)",
            connection);
        command.Parameters.AddWithValue("schemas", schemas.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            nullable[$"{reader.GetString(0)}.{reader.GetString(1)}.{reader.GetString(2)}"] = reader.GetString(3) == "YES";
        }

        return nullable;
    }

    private static async Task WriteJsonAsync(ZipArchive zip, string path, object value, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await stream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(value, Json), cancellationToken);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed record BundleFile(string Path, string? Entity, long? Rows, long Bytes, string Sha256);
}
