// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Contracts;

/// <summary>Implemented by Sync over its conflict inbox: the figures other modules show (the dashboard of Reporting) without reading the Sync tables (OFF-03 RN-6).</summary>
public interface ISyncConflictStats
{
    /// <summary>Counts the OPEN conflicts that are older than 48 hours.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many conflicts have waited too long.</returns>
    Task<int> CountOverdueAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
