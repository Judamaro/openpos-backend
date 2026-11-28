// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>One tax of a line of a completed or voided sale, as stored in the sale.</summary>
/// <param name="Name">The name of the tax.</param>
/// <param name="Type">The type: <c>PERCENT</c> or <c>FIXED_PER_UNIT</c>.</param>
/// <param name="Rate">The rate (a fraction of 100 for percentages, an amount per unit for fixed taxes).</param>
/// <param name="FiscalCode">The fiscal code, if any.</param>
/// <param name="TaxableBase">The base the tax was computed on.</param>
/// <param name="Amount">The tax amount.</param>
public sealed record SaleCompletedLineTax(string Name, string Type, [property: RateString] decimal Rate, string? FiscalCode, [property: MoneyString] decimal TaxableBase, [property: MoneyString] decimal Amount);
