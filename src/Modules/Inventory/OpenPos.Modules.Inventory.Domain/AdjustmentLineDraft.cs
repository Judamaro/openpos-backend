// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Draft of a line, before the adjustment exists.</summary>
/// <param name="VariantId">Variant whose stock changes.</param>
/// <param name="QuantityDelta">Signed quantity change.</param>
/// <param name="UnitCost">Unit cost of an entry, if given.</param>
public sealed record AdjustmentLineDraft(Guid VariantId, decimal QuantityDelta, decimal? UnitCost);
