// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// Handlers of GET /reports/sales and GET /reports/payments. The branch scope comes from the role assignments of the caller; exporting goes through
/// <see cref="IReportExportService"/> (<c>reports.export</c>, audit, 10,000-row limit).
/// </summary>
/// <param name="service">The report service.</param>
/// <param name="exports">The export service.</param>
internal sealed class ReportHandlers(ReportService service, IReportExportService exports) :
    IQueryHandler<SalesReportQuery, ReportResponse>,
    IQueryHandler<PaymentsReportQuery, ReportResponse>
{
    /// <inheritdoc />
    public Task<Result<ReportResponse>> Handle(SalesReportQuery query, CancellationToken cancellationToken) =>
        RunAsync(ReportKind.Sales, query.Request, "sales", cancellationToken);

    /// <inheritdoc />
    public Task<Result<ReportResponse>> Handle(PaymentsReportQuery query, CancellationToken cancellationToken) =>
        RunAsync(ReportKind.Payments, query.Request, "payments", cancellationToken);

    private async Task<Result<ReportResponse>> RunAsync(ReportKind kind, ReportRequest request, string name, CancellationToken cancellationToken)
    {
        var options = ReportExportOptions.Parse(request.Format, request.Delimiter, request.PageSize);
        if (options.IsFailure)
        {
            return options.Error;
        }

        Result<ReportParameters> parameters = await service.ResolveAsync(kind, request, PermissionCodes.ReportsSalesRead, cancellationToken);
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
            return new ReportResponse(result.Value, null, null);
        }

        Result<TabularReport> table = await service.ToTabularAsync(parameters.Value, result.Value, cancellationToken);
        if (table.IsFailure)
        {
            return table.Error;
        }

        Result<ReportExportOutcome> outcome = await exports.ExportAsync(
            new ReportExportRequest(name, export, parameters.Value.ToJson(), parameters.Value.From, parameters.Value.To),
            table.Value,
            cancellationToken);
        return outcome.IsFailure ? outcome.Error : new ReportResponse(null, outcome.Value.File, outcome.Value.JobId);
    }
}
