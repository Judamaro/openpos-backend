// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the Reporting module: sales and payments reports, dashboard and exports.</summary>
internal static class ReportingEndpoints
{
    /// <summary>Maps the reporting endpoints.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapReportingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/reports/sales", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "group_by")] string? groupBy,
                    [FromQuery(Name = "metrics")] string? metrics,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "basis")] string? basis,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new SalesReportQuery(new ReportRequest(from, to, groupBy, metrics, branchId, basis, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("Sales by day, week, month, branch, register, cashier, category or variant (at most 2 dimensions). basis=sale_date|accounting_date. format=csv|pdf needs reports.export (more than 10,000 rows: 202 with a job)")
            .RequirePermission(PermissionCodes.ReportsSalesRead);

        endpoints.MapGet("/reports/payments", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "group_by")] string? groupBy,
                    [FromQuery(Name = "metrics")] string? metrics,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "basis")] string? basis,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new PaymentsReportQuery(new ReportRequest(from, to, groupBy, metrics, branchId, basis, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("What was collected, by payment method (or by day, branch, register, cashier), net of voided sales")
            .RequirePermission(PermissionCodes.ReportsSalesRead);

        endpoints.MapGet("/dashboard", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "period")] string? period,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new DashboardQuery(branchId, period), cancellationToken)).ToHttpResult())
            .WithTags("Reports")
            .WithSummary("KPIs of today, 7d, 30d or the month to date (today read live, cached 60 s); the margin needs reports.margin.read")
            .RequirePermission(PermissionCodes.ReportsDashboardRead);

        var exports = endpoints.MapGroup("/exports").WithTags("Exports");

        exports.MapGet("/{jobId:guid}", async (Guid jobId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetExportJobQuery(jobId), cancellationToken)).ToHttpResult())
            .WithSummary("State of an asynchronous export (only its requester sees it). Needs the permission of the exported data: reports.export, audit.export or system.data.export_all")
            .RequireAnyPermission(PermissionCodes.ReportsExport, PermissionCodes.AuditExport, PermissionCodes.SystemDataExportAll);

        exports.MapGet("/{jobId:guid}/download", async (Guid jobId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new DownloadExportQuery(jobId), cancellationToken))
                    .ToHttpResult(download => Results.File(download.Content.Content, download.Content.Info.ContentType, download.FileName)))
            .WithSummary("The file of a finished export; 409 EXPORT_NOT_READY while building, 410 EXPORT_EXPIRED after 24 hours. Needs reports.export, audit.export or system.data.export_all, according to the export")
            .RequireAnyPermission(PermissionCodes.ReportsExport, PermissionCodes.AuditExport, PermissionCodes.SystemDataExportAll);
    }

    private static IResult Respond(ReportResponse response) =>
        response.File is { } file
            ? Results.File(file.Content, file.ContentType, file.FileName)
            : response.JobId is { } jobId
                ? Results.Accepted($"/api/v1/exports/{jobId}", new { job_id = jobId, status = "PENDING", status_url = $"/api/v1/exports/{jobId}" })
                : Results.Ok(response.Body);
}
