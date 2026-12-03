// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>An export bundle (plain ZIP or the AES-GCM envelope) opened for reading. When it was encrypted it was decrypted to a temporary file that disposing deletes.</summary>
internal sealed class OpenedExport : IAsyncDisposable
{
    private readonly FileStream _file;

    private OpenedExport(FileStream file, ZipArchive zip, ExportManifest manifest)
    {
        _file = file;
        Zip = zip;
        Manifest = manifest;
    }

    /// <summary>Gets the opened archive.</summary>
    public ZipArchive Zip { get; }

    /// <summary>Gets the manifest of the bundle.</summary>
    public ExportManifest Manifest { get; }

    /// <summary>Opens a bundle, decrypting it with the key derived from the password when it is encrypted (the PBKDF2 parameters are in its header).</summary>
    /// <param name="path">The <c>.zip</c> or <c>.zip.enc</c> file.</param>
    /// <param name="password">The password of an encrypted bundle, or null.</param>
    /// <param name="temporaryDirectory">Where the decrypted ZIP is written while it is read.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The opened bundle.</returns>
    /// <exception cref="CryptographicException">The bundle is encrypted and the password is missing or wrong.</exception>
    /// <exception cref="InvalidDataException">The file is not an export bundle.</exception>
    public static async Task<OpenedExport> OpenAsync(string path, string? password, string temporaryDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(temporaryDirectory);
        var temporaryPath = Path.Combine(temporaryDirectory, $".import-{Guid.NewGuid():N}.zip.tmp");
        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            BufferSize = 81920,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
        };
        if (!OperatingSystem.IsWindows())
        {
            // The decrypted bundle holds the whole business: readable by this user only.
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var file = new FileStream(temporaryPath, options);
        try
        {
            await using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            {
                var magic = new byte[4];
                var read = await source.ReadAsync(magic, cancellationToken);
                source.Position = 0;
                if (read == 4 && magic.AsSpan().SequenceEqual("OPBK"u8))
                {
                    if (string.IsNullOrEmpty(password))
                    {
                        throw new CryptographicException("The bundle is encrypted: a password is required.");
                    }

                    var kdf = await ChunkedAesGcm.ReadKdfAsync(source, cancellationToken) ?? throw new CryptographicException("The bundle was not encrypted with a password.");
                    source.Position = 0;
                    await ChunkedAesGcm.DecryptAsync(source, file, kdf.DeriveKey(password), cancellationToken);
                }
                else
                {
                    await source.CopyToAsync(file, cancellationToken);
                }
            }

            file.Position = 0;
            ZipArchive zip;
            try
            {
                zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException("The file is not an export bundle (not a ZIP archive).", exception);
            }

            var entry = zip.GetEntry(ExportManifest.EntryName) ?? throw new InvalidDataException("The bundle has no manifest.json.");
            await using var manifestStream = entry.Open();
            var manifest = await ExportManifest.ReadAsync(manifestStream, cancellationToken);
            return new OpenedExport(file, zip, manifest);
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
    }
}
