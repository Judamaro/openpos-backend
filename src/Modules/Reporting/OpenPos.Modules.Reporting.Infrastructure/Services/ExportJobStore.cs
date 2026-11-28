// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>Reads <c>export_jobs</c> through the module DbContext.</summary>
/// <param name="context">The module DbContext.</param>
internal sealed class ExportJobStore(ReportingDbContext context) : IExportJobReader
{
    /// <inheritdoc />
    public Task<ExportJob?> GetAsync(Guid jobId, CancellationToken cancellationToken) =>
        context.ExportJobs.AsNoTracking().FirstOrDefaultAsync(job => job.Id == jobId, cancellationToken);
}
