// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>A stored asset together with a readable stream; the caller disposes the stream.</summary>
/// <param name="Info">The metadata of the asset.</param>
/// <param name="Content">The readable stream with the bytes of the asset.</param>
public sealed record AssetContent(StoredAsset Info, Stream Content) : IAsyncDisposable
{
    /// <inheritdoc />
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
