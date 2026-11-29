// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>
/// Final step of every exportable report (REP-02 RN-3 and RN-4): checks <c>reports.export</c>, audits the export and either renders the file
/// (up to 10,000 rows) or queues an export job for the worker.
/// </summary>
public interface IReportExportService
{
    /// <summary>Exports an already built report.</summary>
    /// <param name="request">The export request.</param>
    /// <param name="report">The report, built by the caller after its own permission and scope checks.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The file or the job, or a permission failure.</returns>
    Task<Result<ReportExportOutcome>> ExportAsync(ReportExportRequest request, TabularReport report, CancellationToken cancellationToken = default);
}
