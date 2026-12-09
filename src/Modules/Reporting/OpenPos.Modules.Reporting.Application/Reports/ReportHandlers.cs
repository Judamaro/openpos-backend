// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// Handlers of GET /reports/sales, GET /reports/payments and GET /reports/margin. The branch scope comes from the role assignments of the caller; exporting goes through
/// <see cref="IReportExportService"/> (<c>reports.export</c>, audit, 10,000-row limit).
/// </summary>
/// <param name="service">The report service.</param>
/// <param name="exports">The export service.</param>
/// <param name="audit">The audit trail (every margin read is recorded).</param>
internal sealed class ReportHandlers(ReportService service, IReportExportService exports, IAuditLog audit) :
    IQueryHandler<SalesReportQuery, ReportResponse>,
    IQueryHandler<PaymentsReportQuery, ReportResponse>,
    IQueryHandler<MarginReportQuery, ReportResponse>
{
    /// <inheritdoc />
    public Task<Result<ReportResponse>> Handle(SalesReportQuery query, CancellationToken cancellationToken) =>
        RunAsync(ReportKind.Sales, query.Request, "sales", PermissionCodes.ReportsSalesRead, cancellationToken);

    /// <inheritdoc />
    public Task<Result<ReportResponse>> Handle(PaymentsReportQuery query, CancellationToken cancellationToken) =>
        RunAsync(ReportKind.Payments, query.Request, "payments", PermissionCodes.ReportsSalesRead, cancellationToken);

    /// <inheritdoc />
    public Task<Result<ReportResponse>> Handle(MarginReportQuery query, CancellationToken cancellationToken) =>
        RunAsync(ReportKind.Margin, query.Request, "margin", PermissionCodes.ReportsMarginRead, cancellationToken);

    private async Task<Result<ReportResponse>> RunAsync(ReportKind kind, ReportRequest request, string name, string permission, CancellationToken cancellationToken)
    {
        var options = ReportExportOptions.Parse(request.Format, request.Delimiter, request.PageSize);
        if (options.IsFailure)
        {
            return options.Error;
        }

        Result<ReportParameters> parameters = await service.ResolveAsync(kind, request, permission, cancellationToken);
        if (parameters.IsFailure)
        {
            return parameters.Error;
        }

        Result<ReportResultDto> result = await service.RunAsync(parameters.Value, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error;
        }

        if (options.Value is not { } export)
        {
            await AuditMarginAsync(kind, parameters.Value, request.Format, cancellationToken);
            return new ReportResponse(result.Value, null, null);
        }

        Result<TabularReport> table = await service.ToTabularAsync(parameters.Value, result.Value, cancellationToken);
        if (table.IsFailure)
        {
            return table.Error;
        }

        // The audit entry goes before the queue write: a queued job never exists without the record of the margin read.
        await AuditMarginAsync(kind, parameters.Value, request.Format, cancellationToken);
        Result<ReportExportOutcome> outcome = await exports.ExportAsync(
            new ReportExportRequest(name, export, parameters.Value.ToJson(), parameters.Value.From, parameters.Value.To),
            table.Value,
            cancellationToken);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        return new ReportResponse(null, outcome.Value.File, outcome.Value.JobId);
    }

    // The margin is a sensitive figure (Annex A): every read, JSON or export, is on the audit trail with the effective parameters.
    private Task AuditMarginAsync(ReportKind kind, ReportParameters parameters, string? format, CancellationToken cancellationToken) =>
        kind != ReportKind.Margin
            ? Task.CompletedTask
            : audit.RecordAsync(
                new AuditEntry(
                    PermissionCodes.ReportsMarginRead,
                    "report",
                    "margin",
                    After: new
                    {
                        from = parameters.From,
                        to = parameters.To,
                        group_by = parameters.GroupBy,
                        metrics = parameters.Metrics,
                        branch_ids_requested = parameters.BranchFilter,
                        branch_ids = parameters.BranchIds,
                        basis = parameters.Basis == SalesBasis.SaleDate ? "sale_date" : "accounting_date",
                        format = string.IsNullOrWhiteSpace(format) ? "json" : format.ToLowerInvariant(),
                    }),
                cancellationToken);
}
