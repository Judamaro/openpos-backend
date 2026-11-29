// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>A backup file that was decrypted to a temporary ZIP and opened for reading. Disposing deletes the temporary file.</summary>
internal sealed class OpenedBackup : IAsyncDisposable
{
    private readonly FileStream _file;
    private readonly string _temporaryPath;

    private OpenedBackup(FileStream file, string temporaryPath, ZipArchive zip, BackupManifest manifest)
    {
        _file = file;
        _temporaryPath = temporaryPath;
        Zip = zip;
        Manifest = manifest;
    }

    /// <summary>Gets the opened archive.</summary>
    public ZipArchive Zip { get; }

    /// <summary>Gets the manifest of the backup.</summary>
    public BackupManifest Manifest { get; }

    /// <summary>Decrypts a backup file and reads its manifest.</summary>
    /// <param name="path">The encrypted file.</param>
    /// <param name="key">The AES-256 key.</param>
    /// <param name="temporaryDirectory">Where the decrypted ZIP is written while it is read.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The opened backup.</returns>
    /// <exception cref="CryptographicException">The file cannot be decrypted with the key.</exception>
    /// <exception cref="InvalidDataException">The decrypted content is not a backup.</exception>
    public static async Task<OpenedBackup> OpenAsync(string path, byte[] key, string temporaryDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(temporaryDirectory);
        var temporaryPath = Path.Combine(temporaryDirectory, $".open-{Guid.NewGuid():N}.zip.tmp");
        var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await using (var cipher = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            {
                await ChunkedAesGcm.DecryptAsync(cipher, file, key, cancellationToken);
            }

            file.Position = 0;
            var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            var entry = zip.GetEntry(BackupManifest.EntryName) ?? throw new InvalidDataException("The backup has no manifest.");
            await using var manifestStream = entry.Open();
            var manifest = await BackupManifest.ReadAsync(manifestStream, cancellationToken);
            if (manifest.FormatVersion != BackupManifest.CurrentFormatVersion)
            {
                throw new InvalidDataException($"Unsupported backup format {manifest.FormatVersion}.");
            }

            foreach (var table in manifest.Tables)
            {
                if (zip.GetEntry(table.File) is not { } tableEntry || tableEntry.Length != table.Bytes)
                {
                    throw new InvalidDataException($"The entry {table.File} is missing or has the wrong size.");
                }
            }

            foreach (var asset in manifest.Assets)
            {
                if (zip.GetEntry("assets/" + asset.Path) is not { } assetEntry || assetEntry.Length != asset.Size)
                {
                    throw new InvalidDataException($"The asset {asset.Path} is missing or has the wrong size.");
                }
            }

            return new OpenedBackup(file, temporaryPath, zip, manifest);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Zip.Dispose();
        await _file.DisposeAsync();
        if (File.Exists(_temporaryPath))
        {
            File.Delete(_temporaryPath);
        }
    }
}
