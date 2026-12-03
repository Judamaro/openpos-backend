// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Stock;

/// <summary>Stock of a variant in a branch. <c>Threshold</c> is the effective one (branch override, else the variant's); null means alerts are off.</summary>
/// <param name="BranchId">Branch that holds the stock.</param>
/// <param name="VariantId">Variant the stock belongs to.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="OnHand">Quantity physically in the branch.</param>
/// <param name="Reserved">Quantity reserved.</param>
/// <param name="Available">on_hand minus reserved.</param>
/// <param name="AvgCost">Weighted average unit cost.</param>
/// <param name="Threshold">Effective low-stock threshold, or null when alerts are off.</param>
/// <param name="ThresholdOverride">The branch-level override, if any.</param>
/// <param name="IsLow">Whether on_hand is at or below the effective threshold.</param>
/// <param name="UpdatedAt">Instant of the last change.</param>
/// <param name="Version">Optimistic-concurrency version (the <c>ETag</c>).</param>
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
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned;

/// <summary>An entry of the stock ledger as returned by the API.</summary>
/// <param name="Id">Identifier of the movement.</param>
/// <param name="BranchId">Branch whose stock moved.</param>
/// <param name="VariantId">Variant whose stock moved.</param>
/// <param name="Type">Movement type in UPPER_SNAKE.</param>
/// <param name="Quantity">Signed quantity.</param>
/// <param name="UnitCost">Unit cost of the movement.</param>
/// <param name="BalanceAfter">on_hand after the movement.</param>
/// <param name="SourceType">Kind of source document, if any.</param>
/// <param name="SourceId">Source document identifier, if any.</param>
/// <param name="ReasonCode">Adjustment reason code, if any.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="CreatedBy">User that caused the movement.</param>
/// <param name="CreatedAt">Instant of the movement.</param>
/// <param name="OfflineOrigin">Whether it comes from an offline sale.</param>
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

/// <summary>Filter and paging of the stock list query.</summary>
/// <param name="BranchId">Branch to list.</param>
/// <param name="LowOnly">Keep only levels at or below their effective threshold.</param>
/// <param name="Query">Text matched against SKU or name.</param>
/// <param name="Limit">Page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">Sort (<c>on_hand</c>, <c>updated_at</c>, <c>variant_id</c>; <c>-</c> for descending), or null for the variant id.</param>
public sealed record StockListFilter(Guid BranchId, bool LowOnly, string? Query, int Limit, string? Cursor, string? Sort = null);

/// <summary>A low-stock alert as returned by the API.</summary>
/// <param name="Id">Identifier of the alert.</param>
/// <param name="BranchId">Branch where the stock is low.</param>
/// <param name="VariantId">Variant whose stock is low.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="Threshold">Threshold in force when the alert was raised.</param>
/// <param name="OnHandAtTrigger">on_hand when the alert was raised.</param>
/// <param name="Status">ACTIVE, CLEARED or DISMISSED.</param>
/// <param name="TriggeredAt">Instant the alert was raised.</param>
/// <param name="ClearedAt">Instant the alert was cleared, if it was.</param>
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

/// <summary>A stock discrepancy as returned by the API.</summary>
/// <param name="Id">Identifier of the discrepancy.</param>
/// <param name="BranchId">Branch of the shortfall.</param>
/// <param name="VariantId">Variant oversold.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="SaleId">Offline sale that caused it, if known.</param>
/// <param name="QuantityShort">Quantity that stock could not cover.</param>
/// <param name="Status">OPEN or RESOLVED.</param>
/// <param name="CreatedAt">Instant it was opened.</param>
/// <param name="ResolvedBy">User that resolved it.</param>
/// <param name="ResolvedAt">Instant it was resolved.</param>
/// <param name="ResolutionNote">Note left when resolved.</param>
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
/// <param name="VariantId">Variant to reorder.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="OnHand">Current on_hand.</param>
/// <param name="Threshold">Effective threshold.</param>
/// <param name="AvgDailySales">Average units sold per day over the last 30 days.</param>
/// <param name="DaysOfCover">Days the current stock lasts at that pace, or null when nothing was sold.</param>
/// <param name="SuggestedQuantity">Quantity that covers another 30 days at that pace.</param>
public sealed record ReorderSuggestionDto(
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal OnHand,
    [property: QuantityString] decimal Threshold,
    [property: QuantityString] decimal AvgDailySales,
    [property: QuantityString] decimal? DaysOfCover,
    [property: QuantityString] decimal SuggestedQuantity);

/// <summary>The inventory settings as returned by the API.</summary>
/// <param name="AdjustmentApprovalThreshold">Adjustment value above which posting needs approval.</param>
/// <param name="Version">Optimistic-concurrency version (the <c>ETag</c>); 0 while nothing is stored.</param>
public sealed record InventorySettingsDto([property: MoneyString] decimal AdjustmentApprovalThreshold, int Version) : IVersioned
{
    /// <summary>Maps the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The DTO.</returns>
    public static InventorySettingsDto From(InventorySettings settings) => new(settings.AdjustmentApprovalThreshold, settings.Version);
}
