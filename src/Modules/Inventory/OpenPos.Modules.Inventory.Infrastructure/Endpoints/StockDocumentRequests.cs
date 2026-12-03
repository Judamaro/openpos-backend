// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

/// <summary>Body of POST /stock-counts.</summary>
/// <param name="BranchId">Branch to count; defaults to the branch of the token.</param>
/// <param name="Scope">FULL or PARTIAL.</param>
/// <param name="VariantIds">The variants of a PARTIAL count.</param>
/// <param name="Note">Free-text note.</param>
public sealed record CreateStockCountRequest(Guid? BranchId, string? Scope, IReadOnlyList<Guid>? VariantIds, string? Note);

/// <summary>One item of the body of PUT /stock-counts/{id}/lines.</summary>
/// <param name="VariantId">The variant, when sent by id.</param>
/// <param name="Code">Barcode or SKU, when sent by code.</param>
/// <param name="Quantity">The quantity to record.</param>
public sealed record CountItemRequest(Guid? VariantId, string? Code, [property: QuantityString] decimal Quantity);

/// <summary>Body of PUT /stock-counts/{id}/lines.</summary>
/// <param name="Mode">SET or ADD.</param>
/// <param name="Items">Up to 500 items.</param>
public sealed record RecordCountLinesRequest(string? Mode, IReadOnlyList<CountItemRequest>? Items);

/// <summary>Optional body of POST /stock-counts/{id}/submit.</summary>
/// <param name="Uncounted">IGNORE (default) or ZERO.</param>
public sealed record SubmitCountRequest(string? Uncounted);

/// <summary>One line of the body of POST /stock-transfers and PUT /stock-transfers/{id}/lines.</summary>
/// <param name="VariantId">Variant that travels.</param>
/// <param name="Quantity">Quantity to send.</param>
public sealed record TransferLineRequest(Guid VariantId, [property: QuantityString] decimal Quantity);

/// <summary>Body of POST /stock-transfers.</summary>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the transfer.</param>
public sealed record CreateTransferRequest(Guid? FromBranchId, Guid? ToBranchId, string? Note, IReadOnlyList<TransferLineRequest>? Lines);

/// <summary>Body of PUT /stock-transfers/{id}/lines.</summary>
/// <param name="Lines">The new lines.</param>
public sealed record ReplaceTransferLinesRequest(IReadOnlyList<TransferLineRequest>? Lines);

/// <summary>One line of the body of POST /stock-transfers/{id}/receive.</summary>
/// <param name="LineId">The transfer line.</param>
/// <param name="QuantityReceived">Quantity that arrived.</param>
public sealed record TransferReceiptRequest(Guid LineId, [property: QuantityString] decimal QuantityReceived);

/// <summary>Optional body of POST /stock-transfers/{id}/receive.</summary>
/// <param name="Lines">What arrived per line; omitted lines are received in full.</param>
public sealed record ReceiveTransferRequest(IReadOnlyList<TransferReceiptRequest>? Lines);
