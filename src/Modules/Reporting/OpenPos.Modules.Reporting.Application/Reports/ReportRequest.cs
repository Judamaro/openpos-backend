// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>The query string of GET /reports/sales and GET /reports/payments.</summary>
/// <param name="From">First business day (default: 29 days before <c>to</c>).</param>
/// <param name="To">Last business day (default: today in the business time zone).</param>
/// <param name="GroupBy">Comma separated dimensions, at most two.</param>
/// <param name="Metrics">Comma separated metrics.</param>
/// <param name="BranchIds">The raw <c>branch_id</c> values: repeated, <c>all</c> or none (all the branches of the caller).</param>
/// <param name="Basis"><c>sale_date</c> (default) or <c>accounting_date</c>.</param>
/// <param name="Format"><c>json</c> (default), <c>csv</c> or <c>pdf</c>.</param>
/// <param name="Delimiter">The CSV delimiter: comma, semicolon, tab or pipe.</param>
/// <param name="PageSize">The PDF paper: a4 or letter.</param>
public sealed record ReportRequest(
    DateOnly? From,
    DateOnly? To,
    string? GroupBy,
    string? Metrics,
    IReadOnlyList<string>? BranchIds,
    string? Basis,
    string? Format,
    string? Delimiter,
    string? PageSize);
