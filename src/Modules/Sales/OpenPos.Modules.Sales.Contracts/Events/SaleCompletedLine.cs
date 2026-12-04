// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>One line of a completed or voided sale.</summary>
/// <param name="LineId">The line.</param>
/// <param name="LineNo">The position.</param>
/// <param name="VariantId">The variant sold.</param>
/// <param name="Sku">The SKU at the time of the sale.</param>
/// <param name="Name">The name at the time of the sale.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="UnitCost">The average cost of the unit when the stock left (<c>unit_cost_snapshot</c>), or null when no stock was tracked.</param>
/// <param name="GrossAmount">Quantity times unit price.</param>
/// <param name="DiscountAmount">The line discount.</param>
/// <param name="DocumentDiscountShare">The share of the document discount.</param>
/// <param name="NetAmount">The base after discounts.</param>
/// <param name="TaxAmount">The taxes of the line.</param>
/// <param name="Total">Net plus taxes.</param>
/// <param name="Taxes">The taxes of the line.</param>
/// <param name="IsModifier">Whether the line is a modifier sub-line of another line (CAT-05): it adds money and cost but no units; absent in events written before modifiers existed.</param>
/// <param name="ParentLineNo">The <c>line_no</c> of the line a modifier sub-line belongs to, or null.</param>
public sealed record SaleCompletedLine(
    Guid LineId,
    int LineNo,
    Guid VariantId,
    string Sku,
    string Name,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitPrice,
    [property: MoneyString] decimal? UnitCost,
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal DiscountAmount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    IReadOnlyList<SaleCompletedLineTax> Taxes,
    bool IsModifier = false,
    int? ParentLineNo = null);
