// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>GET /audit: entries newest first, filtered by actor, action, entity and range, with cursor pagination (SEG-01 RN-6).</summary>
/// <param name="Filter">The filters.</param>
/// <param name="Cursor">The <c>next_cursor</c> of the previous page.</param>
/// <param name="Limit">The page size.</param>
/// <param name="Sort">The sort (<c>seq</c> or <c>created_at</c>; <c>-</c> for descending), or null for newest first.</param>
public sealed record ListAuditQuery(AuditFilter Filter, string? Cursor, int? Limit, string? Sort = null) : IQuery<CursorPage<AuditEntryDto>>;
