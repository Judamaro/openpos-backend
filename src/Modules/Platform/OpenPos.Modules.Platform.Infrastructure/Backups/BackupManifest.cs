// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// <c>manifest.json</c> of a backup (SEG-02 RN-2): who wrote it, which migrations the schema had, and every table and asset with its size and checksum.
/// Names are snake_case in the file.
/// </summary>
/// <param name="FormatVersion">Version of the backup layout.</param>
/// <param name="CreatedAt">When the dump snapshot was taken.</param>
/// <param name="CoreVersion">The version of the core that wrote the backup.</param>
/// <param name="SchemaVersion">The applied migrations of every schema.</param>
/// <param name="Tables">The tables.</param>
/// <param name="Assets">The asset files.</param>
internal sealed record BackupManifest(
    int FormatVersion,
    DateTimeOffset CreatedAt,
    string CoreVersion,
    IReadOnlyDictionary<string, IReadOnlyList<string>> SchemaVersion,
    IReadOnlyList<ManifestTable> Tables,
    IReadOnlyList<ManifestAsset> Assets)
{
    /// <summary>The current layout version.</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>Name of the manifest entry inside the ZIP.</summary>
    public const string EntryName = "manifest.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = null,
        WriteIndented = true,
    };

    /// <summary>Serializes the manifest.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads a manifest.</summary>
    /// <param name="stream">The manifest entry.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="InvalidDataException">The text is not a manifest.</exception>
    public static async Task<BackupManifest> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<BackupManifest>(stream, Json, cancellationToken)
                ?? throw new InvalidDataException("Empty manifest.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The manifest is not valid JSON.", exception);
        }
    }

    /// <summary>Applied migrations as the JSON stored in <c>backups.schema_version</c>.</summary>
    /// <returns>The JSON text.</returns>
    public string SchemaVersionJson() => JsonSerializer.Serialize(SchemaVersion, Json);

    /// <summary>Tells which schemas the backup has migrations for that the running code does not know.</summary>
    /// <param name="backup">The applied migrations of the backup, per schema.</param>
    /// <param name="known">The migrations compiled into the running code, per schema.</param>
    /// <returns>The schemas that are ahead of the code (empty when the backup is not newer).</returns>
    public static IReadOnlyList<string> SchemasAhead(IReadOnlyDictionary<string, IReadOnlyList<string>> backup, IReadOnlyDictionary<string, IReadOnlyList<string>> known) =>
        [.. backup
            .Where(schema => !known.TryGetValue(schema.Key, out var codeMigrations) || schema.Value.Any(migration => !codeMigrations.Contains(migration, StringComparer.Ordinal)))
            .Select(schema => schema.Key)
            .Order(StringComparer.Ordinal)];

    /// <summary>Tells whether the running code has migrations the backup does not have (the backup is older).</summary>
    /// <param name="backup">The applied migrations of the backup, per schema.</param>
    /// <param name="known">The migrations compiled into the running code, per schema.</param>
    /// <returns>True when the backup predates some migration of the code.</returns>
    public static bool IsOlder(IReadOnlyDictionary<string, IReadOnlyList<string>> backup, IReadOnlyDictionary<string, IReadOnlyList<string>> known) =>
        known.Any(schema => !backup.TryGetValue(schema.Key, out var applied) || schema.Value.Any(migration => !applied.Contains(migration, StringComparer.Ordinal)));
}
