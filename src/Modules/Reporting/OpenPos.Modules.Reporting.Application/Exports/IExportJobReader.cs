// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>Read side of <c>export_jobs</c>.</summary>
public interface IExportJobReader
{
    /// <summary>Finds a job.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The job, or null.</returns>
    Task<ExportJob?> GetAsync(Guid jobId, CancellationToken cancellationToken);
}
