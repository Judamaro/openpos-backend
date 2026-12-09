// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

/// <summary>Implementation of <see cref="ICatalogCursorReader"/> over the snapshot read side.</summary>
/// <param name="queries">The POS read side.</param>
internal sealed class CatalogCursorReader(IPosQueries queries) : ICatalogCursorReader
{
    /// <inheritdoc />
    public async Task<string?> GetLatestCursorAsync(CancellationToken cancellationToken = default) =>
        await queries.LatestPositionAsync(cancellationToken) is { } position ? CursorCodec.Encode(position) : null;
}
