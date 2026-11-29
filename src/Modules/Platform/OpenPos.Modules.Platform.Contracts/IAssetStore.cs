// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>
/// Public API of the Platform module for binary assets (logos, uploads). The registry row joins the current transaction;
/// the bytes live in a pluggable store (filesystem rooted at <c>Assets:Path</c> by default).
/// </summary>
public interface IAssetStore
{
    /// <summary>Stores the bytes and registers the asset.</summary>
    /// <param name="content">The bytes to store.</param>
    /// <param name="contentType">The media type of the content; it must not be blank.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The metadata of the stored asset.</returns>
    Task<StoredAsset> SaveAsync(ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Opens an asset for reading.</summary>
    /// <param name="id">The identifier of the asset.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The asset with a readable stream, or null when it is not registered or its bytes are missing.</returns>
    Task<AssetContent?> OpenAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Reads the metadata of an asset without opening its bytes.</summary>
    /// <param name="id">The identifier of the asset.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The metadata, or null when the asset is not registered.</returns>
    Task<StoredAsset?> GetInfoAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes the registry row and the bytes of an asset; deleting an unknown asset does nothing.</summary>
    /// <param name="id">The identifier of the asset.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the asset is deleted.</returns>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
