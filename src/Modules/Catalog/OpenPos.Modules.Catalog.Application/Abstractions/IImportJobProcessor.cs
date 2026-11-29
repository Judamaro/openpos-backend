// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>
/// Runs the pending import jobs (validation of uploaded files and application of validated ones). The worker calls it on a schedule;
/// integration tests call it directly to run the jobs synchronously.
/// </summary>
public interface IImportJobProcessor
{
    /// <summary>Processes every pending job once and returns how many were handled.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of jobs handled.</returns>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default);
}
