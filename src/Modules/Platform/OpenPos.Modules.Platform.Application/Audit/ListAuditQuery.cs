// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>GET /audit: entries newest first, filtered by actor, action, entity and range, with cursor pagination (SEG-01 RN-6).</summary>
/// <param name="Filter">The filters.</param>
/// <param name="Cursor">The <c>next_cursor</c> of the previous page.</param>
/// <param name="Limit">The page size.</param>
public sealed record ListAuditQuery(AuditFilter Filter, string? Cursor, int? Limit) : IQuery<CursorPage<AuditEntryDto>>;
