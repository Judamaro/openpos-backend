// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>One line of a stock adjustment as returned by the API.</summary>
/// <param name="Id">Identifier of the line.</param>
/// <param name="LineNo">1-based position of the line.</param>
/// <param name="VariantId">Variant whose stock changes.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="QuantityDelta">Signed quantity change.</param>
/// <param name="UnitCost">Unit cost of the movement, if known.</param>
public sealed record AdjustmentLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal QuantityDelta,
    [property: MoneyString] decimal? UnitCost);

/// <summary>A stock adjustment with its lines as returned by the API.</summary>
/// <param name="Id">Identifier of the adjustment.</param>
/// <param name="BranchId">Branch whose stock changes.</param>
/// <param name="Number">Sequential number in the branch.</param>
/// <param name="Code">Display code (<c>AJ-000042</c>).</param>
/// <param name="Status">DRAFT, POSTED or REVERSED.</param>
/// <param name="ReasonCode">Code of the adjustment reason.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="ReversesId">Adjustment reverted by this one, if any.</param>
/// <param name="PostedBy">User that posted it.</param>
/// <param name="PostedAt">Instant it was posted.</param>
/// <param name="TotalValue">Σ |quantity| × unit cost, set when posted.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="CreatedBy">User that created it.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Lines">Lines of the adjustment.</param>
public sealed record StockAdjustmentDto(
    Guid Id,
    Guid BranchId,
    long Number,
    string Code,
    string Status,
    string ReasonCode,
    string? Note,
    Guid? ReversesId,
    Guid? PostedBy,
    DateTimeOffset? PostedAt,
    [property: MoneyString] decimal? TotalValue,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    int Version,
    IReadOnlyList<AdjustmentLineDto> Lines) : OpenPos.SharedKernel.Domain.IVersioned;

/// <summary>An entry of the adjustment reason catalog as returned by the API.</summary>
/// <param name="Code">Stable code of the reason.</param>
/// <param name="Name">Display name.</param>
/// <param name="Direction">IN, OUT or BOTH.</param>
/// <param name="RequiresNote">Whether adjustments with this reason need a note.</param>
/// <param name="IsActive">Whether the reason can still be chosen.</param>
public sealed record AdjustmentReasonDto(string Code, string Name, string Direction, bool RequiresNote, bool IsActive);
