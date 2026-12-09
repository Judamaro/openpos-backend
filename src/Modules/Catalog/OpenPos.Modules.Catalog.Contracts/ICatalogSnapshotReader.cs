// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>A page of the incremental catalog snapshot, as the POS endpoint serves it.</summary>
/// <param name="Changed">The variants created or changed after the cursor, in the shape of <c>GET /pos/catalog-snapshot</c>; they serialize to JSON as they are.</param>
/// <param name="Deleted">The ids of the variants deleted after the cursor.</param>
/// <param name="NextCursor">The cursor to continue from.</param>
/// <param name="HasMore">Whether there are more pages.</param>
/// <param name="CatalogVersion">The version of the catalog at the end of the page.</param>
public sealed record CatalogSnapshotPage(IReadOnlyList<object> Changed, IReadOnlyList<Guid> Deleted, string? NextCursor, bool HasMore, string? CatalogVersion);

/// <summary>Reads a page of the catalog snapshot without going through the HTTP endpoint (the offline pull of Sync, OFF-02 RN-12).</summary>
public interface ICatalogSnapshotReader
{
    /// <summary>Reads the changes after a cursor.</summary>
    /// <param name="since">The cursor of the catalog, or null to start from the beginning.</param>
    /// <param name="limit">The page size.</param>
    /// <param name="changedUpTo">The watermark (exclusive): items changed at or after this instant are left for a later page, because a transaction that stamped them may not have committed yet. Null reads everything.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or an error when the cursor is not valid.</returns>
    Task<Result<CatalogSnapshotPage>> GetPageAsync(string? since, int limit, DateTimeOffset? changedUpTo, CancellationToken cancellationToken = default);
}
