// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>A line of a receipt, from the snapshots stored in the sale.</summary>
/// <param name="Sku">The SKU at the time of the sale.</param>
/// <param name="Name">The name at the time of the sale.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Uom">The unit of measure, for weighed products.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="DiscountAmount">The line discount plus the share of the document discount.</param>
/// <param name="TaxAmount">The taxes of the line.</param>
/// <param name="Total">What the customer pays for the line (net plus taxes).</param>
/// <param name="Note">The note of the line.</param>
/// <param name="IsModifier">Whether the line is a modifier sub-line: printed under its parent, indented with <c>+</c>, with its amount when it adds one (CAT-05).</param>
public sealed record ReceiptLine(
    string Sku,
    string Name,
    [property: QuantityString] decimal Quantity,
    string? Uom,
    [property: MoneyString] decimal UnitPrice,
    [property: MoneyString] decimal DiscountAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    string? Note,
    bool IsModifier = false);
