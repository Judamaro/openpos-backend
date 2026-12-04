// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Counts;

/// <summary>One line of a physical count as returned by the API. <c>ExpectedQuantity</c> and <c>Difference</c> are null for a blind count (INV-04 RN-7).</summary>
/// <param name="Id">Identifier of the line.</param>
/// <param name="LineNo">1-based position of the line.</param>
/// <param name="VariantId">Variant counted.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="ExpectedQuantity">on_hand when the line was last counted.</param>
/// <param name="CountedQuantity">Quantity counted; null while uncounted.</param>
/// <param name="CountedAt">Instant of the last count.</param>
/// <param name="CountedBy">User that last counted.</param>
/// <param name="Difference">Counted minus expected.</param>
/// <param name="UnitCostAtPost">Cost of the adjustment movement, set when posted.</param>
/// <param name="MovementId">Ledger movement the posting wrote, if any.</param>
public sealed record StockCountLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal? ExpectedQuantity,
    [property: QuantityString] decimal? CountedQuantity,
    DateTimeOffset? CountedAt,
    Guid? CountedBy,
    [property: QuantityString] decimal? Difference,
    [property: MoneyString] decimal? UnitCostAtPost,
    Guid? MovementId);

/// <summary>A physical count as returned by the API; lists leave <c>Lines</c> null and the detail carries one page of lines.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="BranchId">Branch counted.</param>
/// <param name="Number">Sequential number in the branch.</param>
/// <param name="Code">Display code (<c>CNT-000042</c>).</param>
/// <param name="Scope">FULL or PARTIAL.</param>
/// <param name="Status">OPEN, SUBMITTED, POSTED or CANCELLED.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="UncountedPolicy">IGNORE or ZERO once submitted.</param>
/// <param name="CreatedBy">User that opened the count.</param>
/// <param name="CreatedAt">Instant it was opened.</param>
/// <param name="SubmittedBy">User that submitted it.</param>
/// <param name="SubmittedAt">Instant it was submitted.</param>
/// <param name="PostedBy">User that posted it.</param>
/// <param name="PostedAt">Instant it was posted.</param>
/// <param name="ApprovedBy">User that approved the posting, when the threshold required it.</param>
/// <param name="CancelledAt">Instant it was cancelled.</param>
/// <param name="LinesTotal">Number of lines in the scope.</param>
/// <param name="LinesCounted">Number of lines already counted.</param>
/// <param name="LinesWithDifference">Number of counted lines with a difference; null for a blind count.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Lines">One page of lines (detail only).</param>
public sealed record StockCountDto(
    Guid Id,
    Guid BranchId,
    long Number,
    string Code,
    string Scope,
    string Status,
    string? Note,
    string? UncountedPolicy,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    Guid? SubmittedBy,
    DateTimeOffset? SubmittedAt,
    Guid? PostedBy,
    DateTimeOffset? PostedAt,
    Guid? ApprovedBy,
    DateTimeOffset? CancelledAt,
    int LinesTotal,
    int LinesCounted,
    int? LinesWithDifference,
    int Version,
    CursorPage<StockCountLineDto>? Lines) : IVersioned;

/// <summary>Result of recording quantities: the lines that changed.</summary>
/// <param name="Updated">The lines as they are after the request.</param>
public sealed record RecordedCountLinesDto(IReadOnlyList<StockCountLineDto> Updated);
