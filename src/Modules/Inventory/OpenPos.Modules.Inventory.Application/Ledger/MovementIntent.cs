// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>
/// One requested stock change. For an entry without a cost the engine uses the current average cost (the catalog cost when the average
/// is still zero); exits always leave at the average cost. <paramref name="CorrelationId"/> lets the caller find its planned movement again.
/// </summary>
/// <param name="VariantId">Variant whose stock changes.</param>
/// <param name="Type">Kind of movement.</param>
/// <param name="Quantity">Signed quantity.</param>
/// <param name="UnitCost">Cost of an entry, or null to use the average or catalog cost.</param>
/// <param name="SourceType">Kind of document that causes the movement.</param>
/// <param name="SourceId">Identifier of that document.</param>
/// <param name="ReasonCode">Adjustment reason code, if any.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="CorrelationId">Caller-defined id to find the planned movement again.</param>
public sealed record MovementIntent(
    Guid VariantId,
    MovementType Type,
    decimal Quantity,
    decimal? UnitCost,
    string? SourceType,
    Guid? SourceId,
    string? ReasonCode,
    string? Note,
    Guid? CorrelationId = null);
