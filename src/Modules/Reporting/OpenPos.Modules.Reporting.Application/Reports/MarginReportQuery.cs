// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>GET /reports/margin (REP-04). Needs <c>reports.margin.read</c> (sensitive): every request, JSON or export, is audited as <c>reports.margin.read</c>.</summary>
/// <param name="Request">The query string.</param>
[Audited(PermissionCodes.ReportsMarginRead)]
[Audited(PermissionCodes.ReportsExport)]
public sealed record MarginReportQuery(ReportRequest Request) : IQuery<ReportResponse>;
