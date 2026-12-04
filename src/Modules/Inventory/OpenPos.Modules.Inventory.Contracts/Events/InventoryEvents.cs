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

/// <summary>A physical count was posted: its differences became COUNT_ADJUST movements (INV-04).</summary>
/// <param name="CountId">Count posted.</param>
/// <param name="BranchId">Branch counted.</param>
/// <param name="Number">Sequential number of the count in its branch.</param>
/// <param name="LinesAdjusted">Number of lines that wrote a movement.</param>
/// <param name="UnitsIn">Units that entered the stock (surpluses).</param>
/// <param name="UnitsOut">Units that left the stock (shortfalls), as a positive quantity.</param>
/// <param name="ValueDifference">Net value of the differences: Σ difference × unit cost (negative when stock was lost).</param>
[IntegrationEventType("stock.count_posted")]
public sealed record StockCountPosted(
    Guid CountId,
    Guid BranchId,
    long Number,
    int LinesAdjusted,
    [property: QuantityString] decimal UnitsIn,
    [property: QuantityString] decimal UnitsOut,
    [property: MoneyString] decimal ValueDifference) : IIntegrationEvent;

/// <summary>Stock left the origin branch in a transfer (INV-05).</summary>
/// <param name="TransferId">Transfer dispatched.</param>
/// <param name="Number">Sequential number of the transfer.</param>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="LineCount">Number of lines.</param>
/// <param name="Units">Units sent.</param>
/// <param name="Value">Σ quantity × unit cost of what was sent.</param>
[IntegrationEventType("stock.transfer_dispatched")]
public sealed record StockTransferDispatched(
    Guid TransferId,
    long Number,
    Guid FromBranchId,
    Guid ToBranchId,
    int LineCount,
    [property: QuantityString] decimal Units,
    [property: MoneyString] decimal Value) : IIntegrationEvent;

/// <summary>The destination received a transfer (INV-05).</summary>
/// <param name="TransferId">Transfer received.</param>
/// <param name="Number">Sequential number of the transfer.</param>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="UnitsSent">Units sent.</param>
/// <param name="UnitsReceived">Units that arrived.</param>
/// <param name="HasDiscrepancy">Whether less arrived than was sent.</param>
[IntegrationEventType("stock.transfer_received")]
public sealed record StockTransferReceived(
    Guid TransferId,
    long Number,
    Guid FromBranchId,
    Guid ToBranchId,
    [property: QuantityString] decimal UnitsSent,
    [property: QuantityString] decimal UnitsReceived,
    bool HasDiscrepancy) : IIntegrationEvent;

/// <summary>One line of a transfer that arrived short.</summary>
/// <param name="LineId">The transfer line.</param>
/// <param name="VariantId">Variant that fell short.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="QuantitySent">Quantity sent.</param>
/// <param name="QuantityReceived">Quantity that arrived.</param>
/// <param name="QuantityShort">Quantity that did not arrive.</param>
public sealed record TransferShortLine(
    Guid LineId,
    Guid VariantId,
    string Sku,
    [property: QuantityString] decimal QuantitySent,
    [property: QuantityString] decimal QuantityReceived,
    [property: QuantityString] decimal QuantityShort);

/// <summary>A transfer arrived with less than was sent; the missing goods do not return to the origin (INV-05 RN-5).</summary>
/// <param name="TransferId">Transfer received.</param>
/// <param name="Number">Sequential number of the transfer.</param>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="UnitsShort">Total units that did not arrive.</param>
/// <param name="Lines">The lines that fell short.</param>
[IntegrationEventType("stock.transfer_discrepancy")]
public sealed record StockTransferDiscrepancy(
    Guid TransferId,
    long Number,
    Guid FromBranchId,
    Guid ToBranchId,
    [property: QuantityString] decimal UnitsShort,
    IReadOnlyList<TransferShortLine> Lines) : IIntegrationEvent;
