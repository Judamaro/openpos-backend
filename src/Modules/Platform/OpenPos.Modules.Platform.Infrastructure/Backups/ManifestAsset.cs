// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>An asset file inside a backup (<c>assets/{path}</c>).</summary>
/// <param name="Id">The asset id.</param>
/// <param name="Path">The path relative to the asset store root.</param>
/// <param name="Size">Size in bytes.</param>
/// <param name="Sha256">SHA-256 of the file.</param>
internal sealed record ManifestAsset(Guid Id, string Path, long Size, string Sha256);
