// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.assets</c>: registry of binary assets kept by the asset store.</summary>
public sealed class Asset
{
    /// <summary>Gets or sets the identifier of the asset.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the media type of the content.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>Gets or sets the size of the content in bytes.</summary>
    public long Size { get; set; }

    /// <summary>Gets or sets the SHA-256 digest of the content as lowercase hexadecimal.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the path of the content relative to the store root.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Gets or sets the moment the asset was stored.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
