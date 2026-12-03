// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>A requested purchase order line, with the unit cost already resolved (given, or proposed from the supplier or the catalog).</summary>
/// <param name="VariantId">Variant ordered.</param>
/// <param name="QuantityOrdered">Quantity ordered.</param>
/// <param name="UnitCost">Net unit cost.</param>
public sealed record PurchaseLineDraft(Guid VariantId, decimal QuantityOrdered, decimal UnitCost);
