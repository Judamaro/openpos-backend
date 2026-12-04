// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Which facts a report reads.</summary>
public enum ReportKind
{
    /// <summary>Sales (REP-01): <c>sales_daily_facts</c> and <c>sales_void_facts</c>.</summary>
    Sales,

    /// <summary>Payments by method (REP-01 RN-3): <c>payments_daily_facts</c> and <c>payments_void_facts</c>.</summary>
    Payments,

    /// <summary>Margin (REP-04): the sales facts with their cost, <c>sales_daily_facts</c> and <c>sales_void_facts</c>.</summary>
    Margin,
}
