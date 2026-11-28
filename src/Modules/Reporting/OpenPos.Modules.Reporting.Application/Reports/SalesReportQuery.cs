// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>GET /reports/sales (REP-01). Exporting also needs <c>reports.export</c> (REP-02) and is audited.</summary>
/// <param name="Request">The query string.</param>
[Audited(PermissionCodes.ReportsExport)]
public sealed record SalesReportQuery(ReportRequest Request) : IQuery<ReportResponse>;
