// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary><c>manifest.json</c> of an export bundle (OSS-05), as <see cref="ExportAllBundleDefinition"/> writes it. Names are snake_case in the file.</summary>
/// <param name="FormatVersion">Version of the bundle layout.</param>
/// <param name="GeneratedAt">When the snapshot was taken.</param>
/// <param name="CoreVersion">The version of the core that wrote the bundle.</param>
/// <param name="SchemaVersion">The applied migrations per schema (absent in bundles written before the field existed).</param>
/// <param name="Counts">Rows per entity.</param>
/// <param name="Files">Every file of the bundle with its size and checksum.</param>
internal sealed record ExportManifest(
    int FormatVersion,
    DateTimeOffset GeneratedAt,
    string CoreVersion,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? SchemaVersion,
    IReadOnlyDictionary<string, long> Counts,
    IReadOnlyList<ExportManifestFile> Files)
{
    /// <summary>Name of the manifest entry inside the ZIP.</summary>
    public const string EntryName = "manifest.json";

    /// <summary>Name of the schema entry inside the ZIP.</summary>
    public const string SchemaEntryName = "schema.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, DictionaryKeyPolicy = null };

    /// <summary>Reads a manifest.</summary>
    /// <param name="stream">The manifest entry.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="InvalidDataException">The text is not a manifest.</exception>
    public static async Task<ExportManifest> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            var manifest = await JsonSerializer.DeserializeAsync<ExportManifest>(stream, Json, cancellationToken) ?? throw new InvalidDataException("Empty manifest.");
            if (manifest.CoreVersion is null || manifest.Counts is null || manifest.Files is null || manifest.Files.Any(file => file is null))
            {
                throw new InvalidDataException("The manifest lacks core_version, counts or files, or lists an empty file.");
            }

            return manifest;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The manifest is not valid JSON.", exception);
        }
    }
}

/// <summary>A file listed in the manifest of an export bundle.</summary>
/// <param name="Path">The path inside the ZIP (<c>data/...csv</c> or <c>assets/...</c>).</param>
/// <param name="Entity">The entity (<c>schema.table</c>) of a data file, or null for an asset.</param>
/// <param name="Rows">The rows of a data file, or null for an asset.</param>
/// <param name="Bytes">The size of the file.</param>
/// <param name="Sha256">The SHA-256 of the file (lowercase hexadecimal).</param>
internal sealed record ExportManifestFile(string Path, string? Entity, long? Rows, long Bytes, string Sha256);
