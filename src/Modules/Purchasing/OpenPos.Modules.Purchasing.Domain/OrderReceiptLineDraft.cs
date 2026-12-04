// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>A requested line of a goods receipt against a purchase order.</summary>
/// <param name="PoLineId">The order line received.</param>
/// <param name="Quantity">Quantity received.</param>
/// <param name="UnitCost">Net unit cost, or null to use the cost of the order line.</param>
public sealed record OrderReceiptLineDraft(Guid PoLineId, decimal Quantity, decimal? UnitCost);
