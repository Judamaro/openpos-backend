// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>The headline figures of the period (REP-03 RN-1). Net sales exclude taxes; the average ticket is the total of the tickets divided by their number.</summary>
/// <param name="NetSales">The net sales of the period.</param>
/// <param name="SalesCount">The number of sales.</param>
/// <param name="AvgTicket">Average ticket.</param>
/// <param name="Units">Units sold.</param>
public sealed record DashboardKpisDto(
    [property: MoneyString] decimal NetSales,
    int SalesCount,
    [property: MoneyString] decimal AvgTicket,
    [property: QuantityString] decimal Units);
