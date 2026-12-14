// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Conflicts;

/// <summary>GET /sync/conflicts (OFF-03 RN-7).</summary>
/// <param name="Status">Optional status: OPEN or RESOLVED.</param>
/// <param name="Kind">Optional kind of conflict.</param>
/// <param name="TerminalId">Optional terminal.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value.</param>
public sealed record ListSyncConflictsQuery(string? Status, string? Kind, Guid? TerminalId, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<SyncConflictDto>>;

/// <summary>GET /sync/conflicts/{id}.</summary>
/// <param name="Id">The conflict.</param>
public sealed record GetSyncConflictQuery(Guid Id) : IQuery<SyncConflictDto>;

/// <summary>POST /sync/conflicts/{id}/resolve (OFF-03 RN-4).</summary>
/// <param name="Id">The conflict.</param>
/// <param name="ExpectedVersion">The version from <c>If-Match</c>.</param>
/// <param name="Resolution">KEEP_CLIENT, KEEP_SERVER, MERGE or DISCARD.</param>
/// <param name="MergeTargetId">For MERGE, the customer that stays (the existing one by default).</param>
/// <param name="Note">Why (required, 500 characters at most).</param>
[Audited(PermissionCodes.SyncConflictsResolve)]
public sealed record ResolveSyncConflictCommand(Guid Id, int ExpectedVersion, string? Resolution, Guid? MergeTargetId, string? Note) : ICommand<SyncConflictDto>;

/// <summary>A conflict of the inbox.</summary>
/// <param name="Id">The conflict.</param>
/// <param name="OpId">The operation that produced it.</param>
/// <param name="Kind">The kind of conflict.</param>
/// <param name="EntityType">The type of entity it is about.</param>
/// <param name="EntityId">The entity it is about.</param>
/// <param name="TerminalId">The terminal that sent the operation.</param>
/// <param name="UserId">The user of the operation on the terminal.</param>
/// <param name="ClientVersion">What the client sent.</param>
/// <param name="ServerVersion">What the server holds or computed.</param>
/// <param name="Status">OPEN or RESOLVED.</param>
/// <param name="Resolution">The resolution chosen.</param>
/// <param name="MergeTargetId">The customer a merge went to.</param>
/// <param name="Note">The note of the resolution.</param>
/// <param name="ResolvedBy">Who resolved it.</param>
/// <param name="ResolvedAt">When it was resolved.</param>
/// <param name="CreatedAt">When it was opened.</param>
/// <param name="PiiRedactedAt">When the personal data of <c>client_version</c> was removed (anonymization or retention); null while intact.</param>
/// <param name="Overdue">True when it is OPEN and older than 48 hours.</param>
/// <param name="Version">Optimistic-concurrency version (the ETag).</param>
public sealed record SyncConflictDto(
    Guid Id,
    Guid OpId,
    string Kind,
    string EntityType,
    Guid EntityId,
    Guid TerminalId,
    Guid? UserId,
    JsonElement ClientVersion,
    JsonElement ServerVersion,
    string Status,
    string? Resolution,
    Guid? MergeTargetId,
    string? Note,
    Guid? ResolvedBy,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PiiRedactedAt,
    bool Overdue,
    int Version) : IVersioned
{
    /// <summary>Maps a conflict.</summary>
    /// <param name="conflict">The conflict.</param>
    /// <param name="now">The current instant (for <c>overdue</c>).</param>
    /// <returns>The DTO.</returns>
    public static SyncConflictDto From(SyncConflict conflict, DateTimeOffset now) =>
        new(
            conflict.Id,
            conflict.OpId,
            conflict.Kind,
            conflict.EntityType,
            conflict.EntityId,
            conflict.TerminalId,
            conflict.UserId,
            JsonSerializer.Deserialize<JsonElement>(conflict.ClientVersion),
            JsonSerializer.Deserialize<JsonElement>(conflict.ServerVersion),
            conflict.Status,
            conflict.Resolution,
            conflict.MergeTargetId,
            conflict.Note,
            conflict.ResolvedBy,
            conflict.ResolvedAt,
            conflict.CreatedAt,
            conflict.PiiRedactedAt,
            conflict.IsOverdue(now),
            conflict.Version);
}
