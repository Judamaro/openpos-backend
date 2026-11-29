// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Metadata of a stored binary asset (<c>platform.assets</c>).</summary>
/// <param name="Id">The identifier of the asset.</param>
/// <param name="ContentType">The media type of the content.</param>
/// <param name="Size">The size of the content in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the content as lowercase hexadecimal.</param>
/// <param name="CreatedAt">The moment the asset was stored.</param>
public sealed record StoredAsset(Guid Id, string ContentType, long Size, string Sha256, DateTimeOffset CreatedAt);
