// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>A requested line of a direct goods receipt (without a purchase order).</summary>
/// <param name="VariantId">Variant received.</param>
/// <param name="Quantity">Quantity received.</param>
/// <param name="UnitCost">Net unit cost.</param>
public sealed record ReceiptLineDraft(Guid VariantId, decimal Quantity, decimal UnitCost);
