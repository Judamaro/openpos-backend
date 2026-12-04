// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>One line of a goods receipt as Inventory needs it: the variant, the positive quantity received and its unit cost.</summary>
/// <param name="VariantId">Variant received.</param>
/// <param name="Quantity">Positive quantity received (up to three decimals).</param>
/// <param name="UnitCost">Net unit cost, zero or more (up to four decimals); it recalculates the weighted average cost.</param>
public sealed record PurchaseStockLineRequest(Guid VariantId, decimal Quantity, decimal UnitCost);
