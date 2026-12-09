// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the Reporting module: sales, payments, margin and inventory valuation reports, dashboard and exports.</summary>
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
                    [FromQuery(Name = "branch_id")] string[]? branchIds,
                    [FromQuery(Name = "basis")] string? basis,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new SalesReportQuery(new ReportRequest(from, to, groupBy, metrics, branchIds, basis, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("Sales by day, week, month, branch, register, cashier, category or variant (at most 2 dimensions). branch_id may be repeated or all (default: every branch of the caller; one outside the caller's scope is 403). incomplete lists the terminals with offline operations still pending. basis=sale_date|accounting_date. format=csv|pdf needs reports.export (more than 10,000 rows: 202 with a job)")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Forbidden)
            .RequirePermission(PermissionCodes.ReportsSalesRead);

        endpoints.MapGet("/reports/payments", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "group_by")] string? groupBy,
                    [FromQuery(Name = "metrics")] string? metrics,
                    [FromQuery(Name = "branch_id")] string[]? branchIds,
                    [FromQuery(Name = "basis")] string? basis,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new PaymentsReportQuery(new ReportRequest(from, to, groupBy, metrics, branchIds, basis, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("What was collected, by payment method (or by day, branch, register, cashier), net of voided sales. branch_id may be repeated or all (default: every branch of the caller; one outside the caller's scope is 403). incomplete lists the terminals with offline operations still pending that may change the figures.")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Forbidden)
            .RequirePermission(PermissionCodes.ReportsSalesRead);

        endpoints.MapGet("/reports/margin", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "group_by")] string? groupBy,
                    [FromQuery(Name = "metrics")] string? metrics,
                    [FromQuery(Name = "branch_id")] string[]? branchIds,
                    [FromQuery(Name = "basis")] string? basis,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new MarginReportQuery(new ReportRequest(from, to, groupBy, metrics, branchIds, basis, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("Net sales, cost and gross margin (margin_pct = margin / net x 100) by the dimensions of the sales report (default: category). Voids subtract their cost too. Lines without a cost snapshot (products that do not track stock) count cost 0. Every request is audited. branch_id may be repeated or all (default: every branch of the caller; one outside the caller's scope is 403). incomplete lists the terminals with offline operations still pending that may change the figures. format=csv|pdf needs reports.export")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Forbidden)
            .RequirePermission(PermissionCodes.ReportsMarginRead);

        endpoints.MapGet("/reports/inventory-valuation", async (
                    [FromQuery(Name = "branch_id")] string[]? branchIds,
                    [FromQuery(Name = "category_id")] Guid? categoryId,
                    [FromQuery(Name = "group_by")] string? groupBy,
                    [FromQuery(Name = "include_zero")] bool? includeZero,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new InventoryValuationQuery(new InventoryValuationRequest(branchIds, categoryId, groupBy, includeZero, format, delimiter, pageSize)), cancellationToken))
                    .ToHttpResult(Respond))
            .WithTags("Reports")
            .WithSummary("What the stock is worth now, by variant (default), category or branch: on hand x average cost (catalog cost when there is no average); negative stock is valued 0. branch_id may be repeated or all (default: every branch of the caller; one outside the caller's scope is 403). incomplete lists the terminals with offline operations still pending that may change the figures. format=csv|pdf needs reports.export (more than 10,000 rows: 202 with a job)")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Forbidden)
            .RequirePermission(PermissionCodes.ReportsInventoryRead);

        endpoints.MapGet("/dashboard", async (
                    [FromQuery(Name = "branch_id")] string[]? branchIds,
                    [FromQuery(Name = "period")] string? period,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new DashboardQuery(branchIds, period), cancellationToken)).ToHttpResult())
            .WithTags("Reports")
            .WithSummary("KPIs of today, 7d, 30d or the month to date (today read live, cached 60 s); the margin needs reports.margin.read. branch_id may be repeated or all (default: every branch of the caller; one outside the caller's scope is 403). incomplete lists the terminals with offline operations still pending that may change the figures.")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Forbidden)
            .RequirePermission(PermissionCodes.ReportsDashboardRead);

        endpoints.MapGet("/branches/sync-status", async (IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new SyncStatusQuery(), cancellationToken)).ToHttpResult())
            .WithTags("Reports")
            .WithSummary("How up to date each branch in the caller's scope is: last_sync_at (oldest last_seen_at of its active terminals), pending_operations (sum of the heartbeats), oldest_pending_at and the terminals with those figures; branches outside the caller's scope are left out")
            .RequirePermission(PermissionCodes.ReportsSalesRead);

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

    private static IResult Respond(InventoryValuationResponse response) =>
        response.File is { } file
            ? Results.File(file.Content, file.ContentType, file.FileName)
            : response.JobId is { } jobId
                ? Results.Accepted($"/api/v1/exports/{jobId}", new { job_id = jobId, status = "PENDING", status_url = $"/api/v1/exports/{jobId}" })
                : Results.Ok(response.Body);

    private static IResult Respond(ReportResponse response) =>
        response.File is { } file
            ? Results.File(file.Content, file.ContentType, file.FileName)
            : response.JobId is { } jobId
                ? Results.Accepted($"/api/v1/exports/{jobId}", new { job_id = jobId, status = "PENDING", status_url = $"/api/v1/exports/{jobId}" })
                : Results.Ok(response.Body);
}
