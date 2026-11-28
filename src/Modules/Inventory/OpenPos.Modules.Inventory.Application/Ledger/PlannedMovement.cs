// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>A movement applied in memory to a locked stock level, waiting for <see cref="StockLedgerEngine.CommitAsync"/>.</summary>
/// <param name="Intent">The request that produced the movement.</param>
/// <param name="Movement">The ledger row to insert.</param>
/// <param name="Applied">What the stock level reported.</param>
/// <param name="Variant">The catalog data of the variant.</param>
/// <param name="EffectiveThreshold">Low-stock threshold in force, or null when alerts are disabled.</param>
public sealed record PlannedMovement(
    MovementIntent Intent,
    StockMovement Movement,
    AppliedMovement Applied,
    SellableVariant Variant,
    decimal? EffectiveThreshold);
