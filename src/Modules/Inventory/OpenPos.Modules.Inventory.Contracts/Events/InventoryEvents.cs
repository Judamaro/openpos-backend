// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;

namespace OpenPos.Modules.Inventory.Contracts.Events;

/// <summary>A stock adjustment was posted or reversed (one envelope per adjustment).</summary>
[IntegrationEventType("stock.adjusted")]
public sealed record StockAdjusted(
    Guid AdjustmentId,
    long Number,
    Guid BranchId,
    string Status,
    string ReasonCode,
    Guid? ReversesId,
    int LineCount,
    decimal TotalValue) : IIntegrationEvent;

/// <summary>One envelope per stock movement written.</summary>
[IntegrationEventType("stock.movement_recorded")]
public sealed record StockMovementRecorded(
    Guid MovementId,
    Guid BranchId,
    Guid VariantId,
    string Sku,
    string Type,
    decimal Quantity,
    decimal UnitCost,
    decimal BalanceAfter,
    string? SourceType,
    Guid? SourceId,
    string? ReasonCode,
    bool OfflineOrigin) : IIntegrationEvent;

/// <summary>on_hand crossed from above the threshold to at or below it (INV-03).</summary>
[IntegrationEventType("stock.low")]
public sealed record StockLow(Guid BranchId, Guid VariantId, string Sku, decimal OnHand, decimal Threshold) : IIntegrationEvent;

/// <summary>on_hand rose back above the threshold and the alert was re-armed (INV-03).</summary>
[IntegrationEventType("stock.replenished")]
public sealed record StockReplenished(Guid BranchId, Guid VariantId, string Sku, decimal OnHand, decimal Threshold) : IIntegrationEvent;

/// <summary>An offline sale left a negative balance the variant does not allow (INV-02 RN-4).</summary>
[IntegrationEventType("stock.negative_detected")]
public sealed record StockNegativeDetected(Guid BranchId, Guid VariantId, string Sku, Guid? SaleId, decimal OnHand, decimal QuantityShort, Guid DiscrepancyId)
    : IIntegrationEvent;
