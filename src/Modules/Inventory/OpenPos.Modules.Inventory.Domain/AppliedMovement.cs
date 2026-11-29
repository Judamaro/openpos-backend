// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>What happened when a movement was applied.</summary>
/// <param name="Type">Kind of movement.</param>
/// <param name="Quantity">Signed quantity applied.</param>
/// <param name="UnitCost">Unit cost of the movement (entry cost, or the average cost for exits).</param>
/// <param name="PreviousOnHand">on_hand before the movement.</param>
/// <param name="BalanceAfter">on_hand after the movement.</param>
/// <param name="AvgCostAfter">Weighted average cost after the movement.</param>
/// <param name="Crossing">Whether the movement crossed the low-stock threshold.</param>
/// <param name="NegativeShortfall">Quantity of an exit that could not be covered by stock on hand (zero when covered).</param>
public sealed record AppliedMovement(
    MovementType Type,
    decimal Quantity,
    decimal UnitCost,
    decimal PreviousOnHand,
    decimal BalanceAfter,
    decimal AvgCostAfter,
    ThresholdCrossing Crossing,
    decimal NegativeShortfall);
