// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>Gross margin of the period (only with <c>reports.margin.read</c>): net sales minus the cost of what was sold.</summary>
/// <param name="Cost">The cost of the units sold.</param>
/// <param name="GrossMargin">Net sales minus cost.</param>
/// <param name="MarginPct">Margin over net sales (<c>"35.00"</c>), or null without sales.</param>
public sealed record DashboardMarginDto([property: MoneyString] decimal Cost, [property: MoneyString] decimal GrossMargin, string? MarginPct);
