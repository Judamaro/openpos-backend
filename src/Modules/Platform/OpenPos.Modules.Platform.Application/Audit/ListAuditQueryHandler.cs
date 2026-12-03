// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Handles <see cref="ListAuditQuery"/>: keyset pagination over the chain sequence, newest first unless a sort is given.</summary>
/// <param name="reader">The audit reader.</param>
internal sealed class ListAuditQueryHandler(IAuditReader reader) : IQueryHandler<ListAuditQuery, CursorPage<AuditEntryDto>>
{
    /// <inheritdoc />
    public async Task<Result<CursorPage<AuditEntryDto>>> Handle(ListAuditQuery query, CancellationToken cancellationToken) =>
        await reader.ListAsync(query.Filter, query.Sort, query.Cursor, PageLimits.Normalize(query.Limit), cancellationToken);
}
