// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>The dashboard (REP-03). <c>sales_by_hour</c> always describes today, because the facts are daily.</summary>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="Period">The period requested.</param>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period (today).</param>
/// <param name="BranchId">The branch asked for when exactly one was, or null (all the branches of the caller, or several).</param>
/// <param name="Kpis">Headline figures.</param>
/// <param name="Comparison">Comparison with the previous week.</param>
/// <param name="SalesByHour">Today's sales by hour.</param>
/// <param name="TopProducts">The ten best sellers by net sales.</param>
/// <param name="PaymentMix">The payment mix.</param>
/// <param name="OpenRegisters">Registers with an open session.</param>
/// <param name="ActiveStockAlerts">Active low-stock alerts.</param>
/// <param name="CashDifferencesWeek">Cash differences of this week.</param>
/// <param name="Margin">Gross margin, null without <c>reports.margin.read</c>.</param>
/// <param name="BackupOverdue">True when no backup succeeded in the last 48 hours (SEG-02 RN-6).</param>
/// <param name="LastBackupAt">When the last successful backup finished, or null when there is none.</param>
/// <param name="SyncConflictsOverdue">How many offline sync conflicts have been OPEN for more than 48 hours (OFF-03 RN-6).</param>
/// <param name="GeneratedAt">When the figures were computed (they may be up to 60 seconds old).</param>
/// <param name="Incomplete">The active terminals with offline operations still pending (OFF-04 RN-4; empty when none).</param>
public sealed record DashboardDto(
    string Currency,
    string Period,
    DateOnly From,
    DateOnly To,
    Guid? BranchId,
    DashboardKpisDto Kpis,
    DashboardComparisonDto Comparison,
    IReadOnlyList<DashboardHourDto> SalesByHour,
    IReadOnlyList<DashboardProductDto> TopProducts,
    IReadOnlyList<DashboardPaymentMixDto> PaymentMix,
    DashboardOpenRegistersDto OpenRegisters,
    int ActiveStockAlerts,
    DashboardCashDifferencesDto CashDifferencesWeek,
    DashboardMarginDto? Margin,
    bool BackupOverdue,
    DateTimeOffset? LastBackupAt,
    int SyncConflictsOverdue,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<IncompleteDataDto> Incomplete);
