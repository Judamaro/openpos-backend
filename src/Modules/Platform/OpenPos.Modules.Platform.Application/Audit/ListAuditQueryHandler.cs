// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Handles <see cref="ListAuditQuery"/>: keyset pagination over the chain sequence, newest first.</summary>
/// <param name="reader">The audit reader.</param>
internal sealed class ListAuditQueryHandler(IAuditReader reader) : IQueryHandler<ListAuditQuery, CursorPage<AuditEntryDto>>
{
    /// <inheritdoc />
    public async Task<Result<CursorPage<AuditEntryDto>>> Handle(ListAuditQuery query, CancellationToken cancellationToken)
    {
        long? after = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!CursorCodec.TryDecode<AuditCursor>(query.Cursor, out var position))
            {
                return Error.Validation("cursor", "is not a valid cursor", "invalid");
            }

            after = position.Seq;
        }

        var limit = PageLimits.Normalize(query.Limit);
        var rows = await reader.ListAsync(query.Filter, after, limit, cancellationToken);
        if (rows.Count <= limit)
        {
            return new CursorPage<AuditEntryDto>(rows, null);
        }

        var page = rows.Take(limit).ToList();
        return new CursorPage<AuditEntryDto>(page, CursorCodec.Encode(new AuditCursor(page[^1].Seq)));
    }

    private sealed record AuditCursor(long Seq);
}
