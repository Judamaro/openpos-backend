// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Metadata of a stored binary asset (<c>platform.assets</c>).</summary>
public sealed record StoredAsset(Guid Id, string ContentType, long Size, string Sha256, DateTimeOffset CreatedAt);

/// <summary>A stored asset together with a readable stream; the caller disposes the stream.</summary>
public sealed record AssetContent(StoredAsset Info, Stream Content) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>
/// Public API of the Platform module for binary assets (logos, uploads). The registry row joins the current transaction;
/// the bytes live in a pluggable store (filesystem rooted at <c>Assets:Path</c> by default).
/// </summary>
public interface IAssetStore
{
    Task<StoredAsset> SaveAsync(ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken = default);

    Task<AssetContent?> OpenAsync(Guid id, CancellationToken cancellationToken = default);

    Task<StoredAsset?> GetInfoAsync(Guid id, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
