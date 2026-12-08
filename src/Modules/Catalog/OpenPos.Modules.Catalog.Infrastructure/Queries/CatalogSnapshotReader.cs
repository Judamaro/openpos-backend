// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

/// <summary>Implementation of <see cref="ICatalogSnapshotReader"/> over the snapshot read side.</summary>
/// <param name="queries">The POS read side.</param>
internal sealed class CatalogSnapshotReader(IPosQueries queries) : ICatalogSnapshotReader
{
    /// <inheritdoc />
    public async Task<Result<CatalogSnapshotPage>> GetPageAsync(string? since, int limit, DateTimeOffset? changedUpTo, CancellationToken cancellationToken = default)
    {
        SnapshotPosition? position = null;
        if (!string.IsNullOrWhiteSpace(since) && !CursorCodec.TryDecode(since, out position))
        {
            return PosErrors.InvalidCursor();
        }

        var (changed, deleted, last, hasMore) = await queries.SnapshotAsync(position, Math.Clamp(limit, 1, 2000), changedUpTo, cancellationToken);
        var next = last is null ? since : CursorCodec.Encode(last);
        return new CatalogSnapshotPage([.. changed.Cast<object>()], deleted, next, hasMore, next);
    }
}
