// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>
/// The common tail of every exportable report (REP-02): <c>reports.export</c> on top of the permission of the report (RN-4), one audit entry per export
/// (<c>report.exported</c>), the file rendered in the request up to <see cref="ReportingOptions.SyncExportMaxRows"/> rows, and a queued
/// <see cref="ExportJob"/> above it (RN-3).
/// </summary>
/// <param name="exporter">The CSV and PDF exporter.</param>
/// <param name="permissions">The permissions of the caller.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="actor">The caller.</param>
/// <param name="context">The module DbContext.</param>
/// <param name="clock">The clock.</param>
/// <param name="options">The module options.</param>
internal sealed class ReportExportService(
    ITabularExporter exporter,
    IPermissionEvaluator permissions,
    IAuditLog audit,
    ICurrentActor actor,
    ReportingDbContext context,
    IClock clock,
    IOptions<ReportingOptions> options) : IReportExportService
{
    /// <inheritdoc />
    public async Task<Result<ReportExportOutcome>> ExportAsync(ReportExportRequest request, TabularReport report, CancellationToken cancellationToken = default)
    {
        var allowed = await permissions.RequireOrOverrideAsync(request.Permission ?? PermissionCodes.ReportsExport, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var rows = report.Rows.Count;
        var format = request.Options.Format.ToString().ToUpperInvariant();
        if (rows <= options.Value.SyncExportMaxRows)
        {
            var file = request.Options.Render(exporter, report);
            await RecordAsync(request, format, rows, null, allowed.Value.AuthorizedBy, cancellationToken);
            return new ReportExportOutcome(file, null, rows);
        }

        var job = ExportJob.Create(
            Guid.CreateVersion7(),
            request.Report,
            request.ParametersJson,
            format,
            request.Options.Delimiter,
            request.Options.PageSize.ToString().ToUpperInvariant(),
            rows,
            actor.UserId ?? Guid.Empty,
            clock.UtcNow);
        context.ExportJobs.Add(job);
        await context.SaveChangesAsync(cancellationToken);
        await RecordAsync(request, format, rows, job.Id, allowed.Value.AuthorizedBy, cancellationToken);
        return new ReportExportOutcome(null, job.Id, rows);
    }

    private Task RecordAsync(ReportExportRequest request, string format, int rows, Guid? jobId, Guid? authorizedBy, CancellationToken cancellationToken) =>
        audit.RecordAsync(
            new AuditEntry(
                "report.exported",
                "report",
                request.Report,
                After: new { report = request.Report, format, from = request.From, to = request.To, rows, job_id = jobId },
                AuthorizedBy: authorizedBy),
            cancellationToken);
}
