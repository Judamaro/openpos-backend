// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>What the caller asks the ledger to apply. <paramref name="Threshold"/> is the effective threshold (null or 0: alerts disabled).</summary>
/// <param name="Type">Kind of movement.</param>
/// <param name="Quantity">Signed quantity: positive for entries, negative for exits.</param>
/// <param name="UnitCost">Cost of an entry; ignored for exits, which leave at the average cost.</param>
/// <param name="AllowNegative">Whether the available quantity may go below zero (variant setting or offline sale).</param>
/// <param name="Threshold">Effective low-stock threshold in force, or null.</param>
public sealed record MovementInput(MovementType Type, decimal Quantity, decimal? UnitCost, bool AllowNegative, decimal? Threshold);
