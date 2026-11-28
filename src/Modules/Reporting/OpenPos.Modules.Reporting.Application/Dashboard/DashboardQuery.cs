// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>GET /dashboard (REP-03).</summary>
/// <param name="BranchId">Restricts the dashboard to one branch.</param>
/// <param name="Period"><c>today</c> (default), <c>7d</c>, <c>30d</c> or <c>mtd</c>.</param>
public sealed record DashboardQuery(Guid? BranchId, string? Period) : IQuery<DashboardDto>;
