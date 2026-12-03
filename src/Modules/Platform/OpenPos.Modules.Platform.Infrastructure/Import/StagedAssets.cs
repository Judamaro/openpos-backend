// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>
/// The asset files of a bundle, written and checksum-verified into a staging folder (<c>.import-staging-{guid}</c>) under the asset root before the import
/// transaction starts. <see cref="Publish"/> moves them into place once the transaction committed; a file it replaces is kept aside and restored if the
/// publication fails half way. Disposing deletes the staging folder (and with it everything that was not published), so a failed or cancelled import leaves nothing.
/// </summary>
internal sealed class StagedAssets : IDisposable
{
    private readonly string _root;
    private readonly string _staging;
    private readonly List<(string Staged, string Final)> _files = [];

    private StagedAssets(string root)
    {
        _root = root;
        _staging = Path.Combine(root, $".import-staging-{Guid.NewGuid():N}");
    }

    /// <summary>Gets the number of staged files.</summary>
    public int Count => _files.Count;

    /// <summary>Writes the assets of the plan into a new staging folder and verifies each against the manifest.</summary>
    /// <param name="opened">The opened bundle.</param>
    /// <param name="plan">The validated plan.</param>
    /// <param name="assetRoot">The asset store folder.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The staged files; the caller disposes them.</returns>
    /// <exception cref="InvalidDataException">An asset path leaves the asset store or an asset does not match its checksum.</exception>
    public static async Task<StagedAssets> StageAsync(OpenedExport opened, ImportPlan plan, string assetRoot, CancellationToken cancellationToken)
    {
        var staged = new StagedAssets(Path.GetFullPath(assetRoot));
        try
        {
            foreach (var asset in plan.Assets)
            {
                var relative = asset.Path["assets/".Length..];
                var final = Path.GetFullPath(Path.Combine(staged._root, relative));
                var temporary = Path.GetFullPath(Path.Combine(staged._staging, relative));
                if (!final.StartsWith(staged._root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    || !temporary.StartsWith(staged._staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"The asset path {asset.Path} escapes the asset store.");
                }

                var entry = opened.Zip.GetEntry(asset.Path) ?? throw new InvalidDataException($"The bundle has no asset {asset.Path}.");
                Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);
                await using (var source = entry.Open())
                await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await source.CopyToAsync(target, cancellationToken);
                }

                if (!string.Equals(await BackupHashes.Sha256FileAsync(temporary, cancellationToken), asset.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"The asset {asset.Path} does not match its checksum.");
                }

                staged._files.Add((temporary, final));
            }

            return staged;
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    /// <summary>Moves the staged files into the asset store. A file that already exists is moved aside first; if any move fails everything published so far is undone.</summary>
    public void Publish()
    {
        var backups = Path.Combine(_staging, ".replaced");
        var published = new List<(string Final, string? Backup)>();
        try
        {
            foreach (var (staged, final) in _files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(final)!);
                string? backup = null;
                if (File.Exists(final))
                {
                    Directory.CreateDirectory(backups);
                    backup = Path.Combine(backups, Guid.NewGuid().ToString("N"));
                    File.Move(final, backup);
                }

                published.Add((final, backup));
                File.Move(staged, final);
            }
        }
        catch
        {
            foreach (var (final, backup) in Enumerable.Reverse(published))
            {
                File.Delete(final);
                if (backup is not null)
                {
                    File.Move(backup, final);
                }
            }

            throw;
        }
    }

    /// <summary>Deletes the staging folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_staging))
        {
            Directory.Delete(_staging, recursive: true);
        }
    }
}
