// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>The tax breakdown of a sale grouped by tax and rate.</summary>
/// <param name="Name">The name of the tax.</param>
/// <param name="Type">The type: <c>PERCENT</c> or <c>FIXED_PER_UNIT</c>.</param>
/// <param name="Rate">The rate.</param>
/// <param name="FiscalCode">The fiscal code, if any.</param>
/// <param name="TaxableBase">The sum of the bases.</param>
/// <param name="TaxAmount">The sum of the tax amounts.</param>
public sealed record SaleCompletedTax(string Name, string Type, decimal Rate, string? FiscalCode, decimal TaxableBase, decimal TaxAmount);
