// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>The stock effect of one posted goods receipt (COM-03).</summary>
/// <param name="BranchId">Branch that receives the goods.</param>
/// <param name="ReceiptId">Identifier of the goods receipt; becomes the source of the movements (<c>GOODS_RECEIPT</c>).</param>
/// <param name="Lines">Lines of the receipt (at least one).</param>
public sealed record PurchaseStockRequest(Guid BranchId, Guid ReceiptId, IReadOnlyList<PurchaseStockLineRequest> Lines);
