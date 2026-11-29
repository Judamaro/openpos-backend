// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>One row of the tax breakdown of a receipt, grouped by tax and rate.</summary>
/// <param name="Name">The name of the tax.</param>
/// <param name="Rate">The rate.</param>
/// <param name="TaxableBase">The base.</param>
/// <param name="TaxAmount">The tax.</param>
/// <param name="IsFixed">Whether the tax is a fixed amount per unit (its rate is an amount, not a percentage).</param>
public sealed record ReceiptTax(string Name, [property: RateString] decimal Rate, [property: MoneyString] decimal TaxableBase, [property: MoneyString] decimal TaxAmount, bool IsFixed = false);
