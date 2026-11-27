// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Json;

namespace OpenPos.Modules.Inventory.Application.Stock;

/// <summary>Stock of a variant in a branch. <c>Threshold</c> is the effective one (branch override, else the variant's); null means alerts are off.</summary>
public sealed record StockLevelDto(
    Guid BranchId,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal OnHand,
    [property: QuantityString] decimal Reserved,
    [property: QuantityString] decimal Available,
    [property: MoneyString] decimal AvgCost,
    [property: QuantityString] decimal? Threshold,
    [property: QuantityString] decimal? ThresholdOverride,
    bool IsLow,
    DateTimeOffset UpdatedAt);

public sealed record StockMovementDto(
    Guid Id,
    Guid BranchId,
    Guid VariantId,
    string Type,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitCost,
    [property: QuantityString] decimal BalanceAfter,
    string? SourceType,
    Guid? SourceId,
    string? ReasonCode,
    string? Note,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    bool OfflineOrigin);

public sealed record StockListFilter(Guid BranchId, bool LowOnly, string? Query, int Limit, string? Cursor);

public sealed record StockAlertDto(
    Guid Id,
    Guid BranchId,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal Threshold,
    [property: QuantityString] decimal OnHandAtTrigger,
    string Status,
    DateTimeOffset TriggeredAt,
    DateTimeOffset? ClearedAt);

public sealed record StockDiscrepancyDto(
    Guid Id,
    Guid BranchId,
    Guid VariantId,
    string Sku,
    string DisplayName,
    Guid? SaleId,
    [property: QuantityString] decimal QuantityShort,
    string Status,
    DateTimeOffset CreatedAt,
    Guid? ResolvedBy,
    DateTimeOffset? ResolvedAt,
    string? ResolutionNote);

/// <summary>A variant at or below its threshold with its recent sales pace (INV-03 RN-5). <c>AvgDailySales</c> is net units sold over the last 30 days divided by 30.</summary>
public sealed record ReorderSuggestionDto(
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal OnHand,
    [property: QuantityString] decimal Threshold,
    [property: QuantityString] decimal AvgDailySales,
    [property: QuantityString] decimal? DaysOfCover,
    [property: QuantityString] decimal SuggestedQuantity);

public sealed record InventorySettingsDto([property: MoneyString] decimal AdjustmentApprovalThreshold);
