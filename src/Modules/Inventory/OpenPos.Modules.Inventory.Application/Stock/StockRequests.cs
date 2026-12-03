// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Stock;

/// <summary>Lists the stock of a branch ordered by variant.</summary>
/// <param name="BranchId">Branch to list; defaults to the branch of the token.</param>
/// <param name="LowOnly">Keep only levels at or below their threshold.</param>
/// <param name="Q">Text matched against SKU or name.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockQuery(Guid? BranchId, bool LowOnly, string? Q, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockLevelDto>>;

/// <summary>Lists the movements of a variant in a branch, newest first.</summary>
/// <param name="BranchId">Branch; defaults to the branch of the token.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockMovementsQuery(Guid? BranchId, Guid VariantId, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockMovementDto>>;

/// <summary>Suggests the variants to reorder in a branch.</summary>
/// <param name="BranchId">Branch; defaults to the branch of the token.</param>
public sealed record ReorderSuggestionsQuery(Guid? BranchId) : IQuery<IReadOnlyList<ReorderSuggestionDto>>;

/// <summary>Lists low-stock alerts, newest first.</summary>
/// <param name="BranchId">Branch filter; defaults to the branch of the token.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockAlertsQuery(Guid? BranchId, string? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockAlertDto>>;

/// <summary>Dismisses an ACTIVE alert.</summary>
/// <param name="Id">Identifier of the alert.</param>
public sealed record DismissStockAlertCommand(Guid Id) : ICommand<StockAlertDto>;

/// <summary>Lists stock discrepancies, newest first.</summary>
/// <param name="BranchId">Branch filter; defaults to the branch of the token.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockDiscrepanciesQuery(Guid? BranchId, string? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockDiscrepancyDto>>;

/// <summary>Marks an OPEN discrepancy RESOLVED once somebody reconciled it (usually with an adjustment).</summary>
/// <param name="Id">Identifier of the discrepancy.</param>
/// <param name="Note">Optional explanation.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ResolveStockDiscrepancyCommand(Guid Id, string? Note) : ICommand<StockDiscrepancyDto>;

/// <summary>PATCH threshold: sets or (null) clears the branch override. 0 disables alerts in the branch for this variant.</summary>
/// <param name="BranchId">Branch; defaults to the branch of the token.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="Threshold">The new override, or null to clear it.</param>
/// <param name="ExpectedVersion">The stock level version the client last saw (<c>If-Match</c>).</param>
public sealed record SetStockThresholdCommand(Guid? BranchId, Guid VariantId, decimal? Threshold, int ExpectedVersion) : ICommand<StockLevelDto>;

/// <summary>Gets the inventory settings.</summary>
public sealed record GetInventorySettingsQuery : IQuery<InventorySettingsDto>;

/// <summary>Updates the adjustment approval threshold.</summary>
/// <param name="AdjustmentApprovalThreshold">New threshold.</param>
/// <param name="ExpectedVersion">The settings version the client last saw (<c>If-Match</c>; 0 when nothing was stored yet).</param>
public sealed record UpdateInventorySettingsCommand(decimal AdjustmentApprovalThreshold, int ExpectedVersion) : ICommand<InventorySettingsDto>;
