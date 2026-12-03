// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Transfers;

/// <summary>One line of a stock transfer as returned by the API.</summary>
/// <param name="Id">Identifier of the line.</param>
/// <param name="LineNo">1-based position of the line.</param>
/// <param name="VariantId">Variant that travels.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="QuantitySent">Quantity sent.</param>
/// <param name="UnitCost">Cost at which the stock left the origin; null until dispatched.</param>
/// <param name="QuantityReceived">Quantity that arrived; null until received.</param>
/// <param name="QuantityShort">Quantity that did not arrive; null until received.</param>
public sealed record StockTransferLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal QuantitySent,
    [property: MoneyString] decimal? UnitCost,
    [property: QuantityString] decimal? QuantityReceived,
    [property: QuantityString] decimal? QuantityShort);

/// <summary>A stock transfer with its lines as returned by the API.</summary>
/// <param name="Id">Identifier of the transfer.</param>
/// <param name="Number">Sequential number.</param>
/// <param name="Code">Display code (<c>TRF-000042</c>).</param>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="Status">DRAFT, DISPATCHED, RECEIVED or CANCELLED.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="HasDiscrepancy">Whether less arrived than was sent.</param>
/// <param name="CreatedBy">User that created it.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="DispatchedBy">User that dispatched it.</param>
/// <param name="DispatchedAt">Instant it was dispatched.</param>
/// <param name="ReceivedBy">User that received it.</param>
/// <param name="ReceivedAt">Instant it was received.</param>
/// <param name="CancelledAt">Instant it was cancelled.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Lines">Lines of the transfer.</param>
public sealed record StockTransferDto(
    Guid Id,
    long Number,
    string Code,
    Guid FromBranchId,
    Guid ToBranchId,
    string Status,
    string? Note,
    bool HasDiscrepancy,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    Guid? DispatchedBy,
    DateTimeOffset? DispatchedAt,
    Guid? ReceivedBy,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? CancelledAt,
    int Version,
    IReadOnlyList<StockTransferLineDto> Lines) : IVersioned;
