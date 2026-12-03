// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>A payment of a receipt (never card data: only the reference of the terminal voucher).</summary>
/// <param name="Method">The name of the method at the time of the sale.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Amount">The net amount applied to the sale.</param>
/// <param name="TenderedAmount">The money handed over (cash only).</param>
/// <param name="ChangeAmount">The change returned.</param>
/// <param name="Reference">The reference.</param>
/// <param name="CardBrand">The card brand, if captured (UPPER_SNAKE).</param>
/// <param name="Last4">The last four digits of the card, if captured.</param>
public sealed record ReceiptPayment(
    string Method,
    string Kind,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? TenderedAmount,
    [property: MoneyString] decimal ChangeAmount,
    string? Reference,
    string? CardBrand = null,
    string? Last4 = null);
