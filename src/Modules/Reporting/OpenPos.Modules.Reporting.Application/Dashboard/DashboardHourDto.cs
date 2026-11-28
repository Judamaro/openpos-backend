// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>Sales of one hour of today in the business time zone.</summary>
/// <param name="Hour">The hour, 0 to 23.</param>
/// <param name="SalesCount">Sales in the hour.</param>
/// <param name="NetSales">Net sales in the hour.</param>
public sealed record DashboardHourDto(int Hour, int SalesCount, [property: MoneyString] decimal NetSales);
