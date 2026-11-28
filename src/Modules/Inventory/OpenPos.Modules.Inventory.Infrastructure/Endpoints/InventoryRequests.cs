// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

/// <summary>One line of the body of POST /stock-adjustments.</summary>
/// <param name="VariantId">Variant whose stock changes.</param>
/// <param name="QuantityDelta">Signed quantity change.</param>
/// <param name="UnitCost">Unit cost of an entry, if given.</param>
public sealed record AdjustmentLineRequest(Guid VariantId, [property: QuantityString] decimal QuantityDelta, [property: MoneyString] decimal? UnitCost);

/// <summary>Body of POST /stock-adjustments.</summary>
/// <param name="Id">Client-chosen identifier, or null to generate one.</param>
/// <param name="BranchId">Branch of the adjustment; defaults to the branch of the token.</param>
/// <param name="ReasonCode">Code of the adjustment reason.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the adjustment.</param>
/// <param name="Post">Whether to post the adjustment right away.</param>
public sealed record CreateAdjustmentRequest(Guid? Id, Guid? BranchId, string? ReasonCode, string? Note, IReadOnlyList<AdjustmentLineRequest>? Lines, bool? Post);

/// <summary>Optional body of POST /stock-adjustments/{id}/reverse.</summary>
/// <param name="Note">Optional note appended to the reversal's.</param>
public sealed record ReverseAdjustmentRequest(string? Note);

/// <summary>Optional body of POST /stock-discrepancies/{id}/resolve.</summary>
/// <param name="Note">Optional explanation.</param>
public sealed record ResolveDiscrepancyRequest(string? Note);

/// <summary>PATCH body. <c>low_stock_threshold</c> is required: a number sets the branch override, <c>null</c> clears it, 0 disables alerts.</summary>
/// <param name="LowStockThreshold">The new override, or null to clear it.</param>
public sealed record SetThresholdRequest(Patchable<decimal?> LowStockThreshold);

/// <summary>Body of PUT /settings/inventory.</summary>
/// <param name="AdjustmentApprovalThreshold">Adjustment value above which posting needs approval.</param>
public sealed record UpdateInventorySettingsRequest([property: MoneyString] decimal AdjustmentApprovalThreshold);
