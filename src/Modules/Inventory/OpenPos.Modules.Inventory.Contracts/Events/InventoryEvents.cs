// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts.Events;

/// <summary>A stock adjustment was posted or reversed (one envelope per adjustment).</summary>
/// <param name="AdjustmentId">Adjustment posted or reversed.</param>
/// <param name="Number">Sequential number of the adjustment in its branch.</param>
/// <param name="BranchId">Branch of the adjustment.</param>
/// <param name="Status">POSTED, or REVERSAL_POSTED for a reversal.</param>
/// <param name="ReasonCode">Adjustment reason code.</param>
/// <param name="ReversesId">Adjustment reverted by this one, if any.</param>
/// <param name="LineCount">Number of lines.</param>
/// <param name="TotalValue">Σ |quantity| × unit cost.</param>
[IntegrationEventType("stock.adjusted")]
public sealed record StockAdjusted(
    Guid AdjustmentId,
    long Number,
    Guid BranchId,
    string Status,
    string ReasonCode,
    Guid? ReversesId,
    int LineCount,
    [property: MoneyString] decimal TotalValue) : IIntegrationEvent;

/// <summary>One envelope per stock movement written.</summary>
/// <param name="MovementId">Ledger entry identifier.</param>
/// <param name="BranchId">Branch whose stock moved.</param>
/// <param name="VariantId">Variant whose stock moved.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="Type">Movement type in UPPER_SNAKE.</param>
/// <param name="Quantity">Signed quantity.</param>
/// <param name="UnitCost">Unit cost of the movement.</param>
/// <param name="BalanceAfter">on_hand after the movement.</param>
/// <param name="SourceType">Kind of source document, if any.</param>
/// <param name="SourceId">Source document identifier, if any.</param>
/// <param name="ReasonCode">Adjustment reason code, if any.</param>
/// <param name="OfflineOrigin">Whether it comes from an offline sale.</param>
[IntegrationEventType("stock.movement_recorded")]
public sealed record StockMovementRecorded(
    Guid MovementId,
    Guid BranchId,
    Guid VariantId,
    string Sku,
    string Type,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitCost,
    [property: QuantityString] decimal BalanceAfter,
    string? SourceType,
    Guid? SourceId,
    string? ReasonCode,
    bool OfflineOrigin) : IIntegrationEvent;

/// <summary>on_hand crossed from above the threshold to at or below it (INV-03).</summary>
/// <param name="BranchId">Branch where the stock is low.</param>
/// <param name="VariantId">Variant whose stock is low.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="OnHand">Current on_hand.</param>
/// <param name="Threshold">Threshold in force.</param>
[IntegrationEventType("stock.low")]
public sealed record StockLow(Guid BranchId, Guid VariantId, string Sku, [property: QuantityString] decimal OnHand, [property: QuantityString] decimal Threshold) : IIntegrationEvent;

/// <summary>on_hand rose back above the threshold and the alert was re-armed (INV-03).</summary>
/// <param name="BranchId">Branch where the stock recovered.</param>
/// <param name="VariantId">Variant whose stock recovered.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="OnHand">Current on_hand.</param>
/// <param name="Threshold">Threshold in force.</param>
[IntegrationEventType("stock.replenished")]
public sealed record StockReplenished(Guid BranchId, Guid VariantId, string Sku, [property: QuantityString] decimal OnHand, [property: QuantityString] decimal Threshold) : IIntegrationEvent;

/// <summary>An offline sale left a negative balance the variant does not allow (INV-02 RN-4).</summary>
/// <param name="BranchId">Branch of the shortfall.</param>
/// <param name="VariantId">Variant oversold.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="SaleId">Offline sale that caused it, if known.</param>
/// <param name="OnHand">Resulting negative balance.</param>
/// <param name="QuantityShort">Quantity that stock could not cover.</param>
/// <param name="DiscrepancyId">Discrepancy opened for it.</param>
[IntegrationEventType("stock.negative_detected")]
public sealed record StockNegativeDetected(Guid BranchId, Guid VariantId, string Sku, Guid? SaleId, [property: QuantityString] decimal OnHand, [property: QuantityString] decimal QuantityShort, Guid DiscrepancyId)
    : IIntegrationEvent;
