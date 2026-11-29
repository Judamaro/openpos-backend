// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Handles <see cref="ExportAuditQuery"/> through the shared report export service (permission <c>audit.export</c>, its own audit entry, export job above 10,000 rows).</summary>
/// <param name="reader">The audit reader.</param>
/// <param name="export">The shared export service.</param>
internal sealed class ExportAuditQueryHandler(IAuditReader reader, IReportExportService export) : IQueryHandler<ExportAuditQuery, ReportExportOutcome>
{
    /// <inheritdoc />
    public async Task<Result<ReportExportOutcome>> Handle(ExportAuditQuery query, CancellationToken cancellationToken)
    {
        var entries = await reader.ListForExportAsync(query.Filter, AuditReport.MaxRows, cancellationToken);
        var report = AuditReport.Build(entries, query.Filter);
        var request = new ReportExportRequest(
            AuditReport.Name,
            query.Options,
            query.Filter.ToJson(),
            query.Filter.From is { } from ? DateOnly.FromDateTime(from.UtcDateTime) : null,
            query.Filter.To is { } to ? DateOnly.FromDateTime(to.UtcDateTime) : null,
            PermissionCodes.AuditExport);
        return await export.ExportAsync(request, report, cancellationToken);
    }
}
