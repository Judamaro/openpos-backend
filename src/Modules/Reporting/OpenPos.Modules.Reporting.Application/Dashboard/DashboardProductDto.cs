// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>A product of the top 10 of the period.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Name">The name.</param>
/// <param name="Units">Units sold.</param>
/// <param name="NetSales">Net sales.</param>
public sealed record DashboardProductDto(Guid VariantId, string? Name, [property: QuantityString] decimal Units, [property: MoneyString] decimal NetSales);
