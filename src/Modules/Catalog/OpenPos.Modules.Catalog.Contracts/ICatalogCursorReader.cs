// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>Where the catalog stands, as the opaque cursor of the POS snapshot: a terminal that holds the catalog up to it asks <c>GET /pos/catalog-snapshot?since=</c> for the rest.</summary>
public interface ICatalogCursorReader
{
    /// <summary>The cursor of the most recent change of the catalog.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cursor, or null when the catalog has no variants yet.</returns>
    Task<string?> GetLatestCursorAsync(CancellationToken cancellationToken = default);
}
