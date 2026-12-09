// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Abstractions;

/// <summary>Read side of the conflict inbox (Dapper).</summary>
internal interface ISyncConflictQueries
{
    /// <summary>Lists the conflicts.</summary>
    /// <param name="status">Optional status (upper case).</param>
    /// <param name="kind">Optional kind (upper case).</param>
    /// <param name="terminalId">Optional terminal.</param>
    /// <param name="now">The current instant (for <c>overdue</c>).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<SyncConflictDto>>> ListAsync(string? status, string? kind, Guid? terminalId, DateTimeOffset now, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>A conflict.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="now">The current instant (for <c>overdue</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The conflict, or null.</returns>
    Task<SyncConflictDto?> GetAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken);
}
