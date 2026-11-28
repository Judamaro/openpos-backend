// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>Comparison with the same days of the previous week (the period shifted back by seven days).</summary>
/// <param name="From">First day of the compared period.</param>
/// <param name="To">Last day of the compared period.</param>
/// <param name="NetSales">Net sales of the compared period.</param>
/// <param name="NetSalesChangePct">Percentage change of the net sales (<c>"20.00"</c> is +20%), or null when the previous figure is zero.</param>
public sealed record DashboardComparisonDto(
    DateOnly From,
    DateOnly To,
    [property: MoneyString] decimal NetSales,
    string? NetSalesChangePct);
