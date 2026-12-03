// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>GET /backups: the backups newest first, with cursor pagination.</summary>
/// <param name="Cursor">The <c>next_cursor</c> of the previous page.</param>
/// <param name="Limit">The page size.</param>
/// <param name="Sort">The sort (<c>started_at</c>; <c>-</c> for descending), or null for newest first.</param>
public sealed record ListBackupsQuery(string? Cursor, int? Limit, string? Sort = null) : IQuery<CursorPage<BackupDto>>;
