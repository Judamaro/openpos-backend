// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>
/// Everything <c>pos import-full</c> checks before it writes a byte (OSS-05): the format and core version, that no file of the bundle was altered (SHA-256, size
/// and row count of the manifest), that the bundle carries nothing unlisted, and that every CSV header fits the live tables (a column the live table lacks is an
/// error; a live column the bundle lacks must be nullable, have a default or be a secret that the export dropped, which gets a placeholder).
/// </summary>
/// <param name="migrations">The migration inventory of the running code.</param>
internal sealed class ExportBundleValidator(MigrationInventory migrations)
{
    /// <summary>The entities that are never loaded although a bundle may carry them: what the export skips, and API keys (their secret cannot be exported).</summary>
    private static readonly IReadOnlySet<string> NeverImported = new HashSet<string>(ExportAllBundleDefinition.SkippedTables, StringComparer.Ordinal) { "identity.api_keys" };

    /// <summary>Validates a bundle against the live database.</summary>
    /// <param name="export">The opened bundle.</param>
    /// <param name="catalog">The live catalog.</param>
    /// <param name="connection">An open connection to the live database.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The plan, or why the bundle is refused.</returns>
    public async Task<Result<ImportPlan>> ValidateAsync(OpenedExport export, DatabaseCatalog catalog, NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var manifest = export.Manifest;
        if (manifest.FormatVersion != ExportAllBundle.FormatVersion)
        {
            return PlatformErrors.BackupIncompatible($"Unsupported export format {manifest.FormatVersion} (this version reads format {ExportAllBundle.FormatVersion}).");
        }

        if (CoreVersion.IsNewer(manifest.CoreVersion, AppVersion.Informational))
        {
            return PlatformErrors.BackupNewerThanCore([$"core {manifest.CoreVersion}, running {AppVersion.Informational}"]);
        }

        if (manifest.SchemaVersion is { } applied && BackupManifest.SchemasAhead(applied, migrations.Known()) is { Count: > 0 } ahead)
        {
            return PlatformErrors.BackupNewerThanCore(ahead);
        }

        var listed = manifest.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in export.Zip.Entries.Where(entry => entry.FullName.StartsWith("data/", StringComparison.Ordinal) || entry.FullName.StartsWith("assets/", StringComparison.Ordinal)))
        {
            if (!entry.FullName.EndsWith('/') && !listed.Contains(entry.FullName))
            {
                return PlatformErrors.BackupIncompatible($"The bundle contains {entry.FullName}, which the manifest does not list.");
            }
        }

        var schema = await ReadSchemaAsync(export, cancellationToken);
        if (schema.IsFailure)
        {
            return schema.Error;
        }

        var live = catalog.Tables.ToDictionary(table => table.Key, StringComparer.Ordinal);
        var liveColumns = await LoadLiveColumnsAsync(connection, catalog.Schemas, cancellationToken);
        var loaded = new Dictionary<string, ImportTable>(StringComparer.Ordinal);
        var assets = new List<ExportManifestFile>();
        foreach (var file in manifest.Files)
        {
            var isData = file.Path.StartsWith("data/", StringComparison.Ordinal);
            if (!isData && !file.Path.StartsWith("assets/", StringComparison.Ordinal))
            {
                return PlatformErrors.BackupIncompatible($"Unexpected file {file.Path} in the manifest.");
            }

            if (!isData && !IsSafeAssetPath(file.Path))
            {
                return PlatformErrors.BackupIncompatible($"The asset path {file.Path} is not a plain relative path inside assets/.");
            }

            var entry = export.Zip.GetEntry(file.Path);
            if (entry is null)
            {
                return PlatformErrors.BackupIncompatible($"The bundle has no entry {file.Path}.");
            }

            var scan = await CsvScan.ReadAsync(entry, isData, cancellationToken);
            if (scan.Bytes != file.Bytes || !string.Equals(scan.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return Error.From(ErrorCodes.BackupChecksumMismatch, detail: $"{file.Path} does not match the checksum of the manifest.");
            }

            if (!isData)
            {
                assets.Add(file);
                continue;
            }

            var table = PlanTable(file, scan, manifest, schema.Value, live, liveColumns);
            if (table.IsFailure)
            {
                return table.Error;
            }

            if (table.Value is not null)
            {
                loaded[table.Value.Table.Key] = table.Value;
            }
        }

        var ordered = catalog.Tables.Where(table => loaded.ContainsKey(table.Key)).Select(table => loaded[table.Key]).ToList();
        var toEmpty = catalog.Tables.Where(table => loaded.ContainsKey(table.Key) || table.Key == "identity.api_keys").ToList();
        return new ImportPlan(ordered, toEmpty, assets, ordered.Sum(table => table.File.Rows ?? 0));
    }

    /// <summary>Whether an asset path of the manifest is <c>assets/</c> followed by one or more plain segments (no rooted path, <c>.</c>/<c>..</c>, backslash or empty segment).</summary>
    private static bool IsSafeAssetPath(string path)
    {
        const string prefix = "assets/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.Contains('\\') || path.Contains('\0') || Path.IsPathRooted(path))
        {
            return false;
        }

        var segments = path[prefix.Length..].Split('/');
        return segments.All(segment => segment.Length > 0 && segment is not ("." or "..") && !segment.Contains(':'));
    }

    private static Result<ImportTable?> PlanTable(
        ExportManifestFile file,
        CsvScan scan,
        ExportManifest manifest,
        Dictionary<string, HashSet<string>> schema,
        Dictionary<string, TableInfo> live,
        Dictionary<string, Dictionary<string, LiveColumn>> liveColumns)
    {
        var entity = file.Entity ?? string.Empty;
        if (NeverImported.Contains(entity))
        {
            return (ImportTable?)null;
        }

        if (!live.TryGetValue(entity, out var table))
        {
            return PlatformErrors.BackupIncompatible($"The installation has no table {entity}.");
        }

        if (file.Rows != scan.Rows || (manifest.Counts.TryGetValue(entity, out var counted) && counted != scan.Rows))
        {
            return PlatformErrors.BackupIncompatible($"{entity}: the manifest and the file disagree on the number of rows ({scan.Rows} in the file).");
        }

        var columns = liveColumns.GetValueOrDefault(entity) ?? [];
        var extra = scan.Header.Where(column => !columns.ContainsKey(column)).ToList();
        if (extra.Count > 0)
        {
            return PlatformErrors.BackupIncompatible($"{entity} has no column(s) {string.Join(", ", extra)} (the export comes from a different structure).");
        }

        if (!schema.TryGetValue(entity, out var declared) || !declared.SetEquals(scan.Header))
        {
            return PlatformErrors.BackupIncompatible($"{entity}: the columns of schema.json and of the CSV header differ.");
        }

        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in columns.Values.Where(column => !scan.Header.Contains(column.Name, StringComparer.Ordinal)))
        {
            if (column.Nullable || column.HasDefault)
            {
                continue;
            }

            var placeholder = ExportAllBundleDefinition.IsSecretColumn(column.Name) ? Placeholder(entity, column) : null;
            if (placeholder is null)
            {
                return PlatformErrors.BackupIncompatible($"{entity}.{column.Name} is mandatory but the export does not carry it.");
            }

            defaults[column.Name] = placeholder;
        }

        return new ImportTable(table, file, scan.Header, defaults);
    }

    /// <summary>The value a secret column that the export dropped takes while the data loads: a flag that forces a password change, or a placeholder no hash verifies against.</summary>
    private static string? Placeholder(string entity, LiveColumn column)
    {
        if (entity == "identity.users" && column.Name == "must_change_password")
        {
            return "true";
        }

        return column.DataType is "character varying" or "text" or "character" ? ImportedCredentials.PlaceholderSql : null;
    }

    private static async Task<Result<Dictionary<string, HashSet<string>>>> ReadSchemaAsync(OpenedExport export, CancellationToken cancellationToken)
    {
        var entry = export.Zip.GetEntry(ExportManifest.SchemaEntryName);
        if (entry is null)
        {
            return PlatformErrors.BackupIncompatible("The bundle has no schema.json.");
        }

        try
        {
            await using var stream = entry.Open();
            var document = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
            var schema = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var (entity, node) in document!["entities"]!.AsObject())
            {
                schema[entity] = [.. node!["columns"]!.AsArray().Select(column => column!["name"]!.GetValue<string>())];
            }

            return schema;
        }
        catch (Exception exception) when (exception is JsonException or NullReferenceException or InvalidOperationException or FormatException)
        {
            return PlatformErrors.BackupIncompatible("schema.json is not valid.");
        }
    }

    private static async Task<Dictionary<string, Dictionary<string, LiveColumn>>> LoadLiveColumnsAsync(NpgsqlConnection connection, IReadOnlyList<string> schemas, CancellationToken cancellationToken)
    {
        var columns = new Dictionary<string, Dictionary<string, LiveColumn>>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(
            """
            SELECT table_schema, table_name, column_name, is_nullable, column_default, is_identity, is_generated, data_type
              FROM information_schema.columns WHERE table_schema = ANY(@schemas)
            """,
            connection);
        command.Parameters.AddWithValue("schemas", schemas.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var key = $"{reader.GetString(0)}.{reader.GetString(1)}";
            if (!columns.TryGetValue(key, out var table))
            {
                table = new Dictionary<string, LiveColumn>(StringComparer.Ordinal);
                columns[key] = table;
            }

            var name = reader.GetString(2);
            var generated = reader.GetString(6) != "NEVER";
            table[name] = new LiveColumn(name, reader.GetString(3) == "YES", !reader.IsDBNull(4) || reader.GetString(5) == "YES" || generated, reader.GetString(7));
        }

        return columns;
    }

    private sealed record LiveColumn(string Name, bool Nullable, bool HasDefault, string DataType);
}
