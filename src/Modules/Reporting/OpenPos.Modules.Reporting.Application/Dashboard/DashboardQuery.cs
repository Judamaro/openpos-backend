// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>GET /dashboard (REP-03). Computing the figures with the margin (<c>reports.margin.read</c>, sensitive) is audited as <c>reports.margin.read</c>.</summary>
/// <param name="BranchIds">The raw <c>branch_id</c> values: repeated, <c>all</c> or none (all the branches of the caller).</param>
/// <param name="Period"><c>today</c> (default), <c>7d</c>, <c>30d</c> or <c>mtd</c>.</param>
[Audited(PermissionCodes.ReportsMarginRead)]
public sealed record DashboardQuery(IReadOnlyList<string>? BranchIds, string? Period) : IQuery<DashboardDto>;
