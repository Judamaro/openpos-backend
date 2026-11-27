// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Json;

namespace OpenPos.Modules.Inventory.Application.Adjustments;

public sealed record AdjustmentLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal QuantityDelta,
    [property: MoneyString] decimal? UnitCost);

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

public sealed record AdjustmentReasonDto(string Code, string Name, string Direction, bool RequiresNote, bool IsActive);
