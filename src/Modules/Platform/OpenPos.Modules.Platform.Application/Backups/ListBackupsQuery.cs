// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>GET /backups: the backups newest first, with cursor pagination.</summary>
/// <param name="Cursor">The <c>next_cursor</c> of the previous page.</param>
/// <param name="Limit">The page size.</param>
public sealed record ListBackupsQuery(string? Cursor, int? Limit) : IQuery<CursorPage<BackupDto>>;
