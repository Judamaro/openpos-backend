// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>A purchase order line that a receipt would take above what is pending.</summary>
/// <param name="PoLineId">The order line.</param>
/// <param name="VariantId">Its variant.</param>
/// <param name="Pending">Quantity pending before the receipt.</param>
/// <param name="Received">Quantity of the receipt for the line.</param>
/// <param name="Excess">Received minus pending.</param>
public sealed record OverReceiptLine(Guid PoLineId, Guid VariantId, decimal Pending, decimal Received, decimal Excess);
