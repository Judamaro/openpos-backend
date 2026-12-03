// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>One line of a sale as Inventory needs it: the variant and the positive quantity sold.</summary>
/// <param name="VariantId">Variant sold.</param>
/// <param name="Quantity">Positive quantity sold.</param>
public sealed record SaleStockLineRequest(Guid VariantId, decimal Quantity);

/// <summary>The stock effect of one sale (INV-02). <paramref name="OfflineOrigin"/> sales are always accepted.</summary>
/// <param name="BranchId">Branch where the sale happened.</param>
/// <param name="SaleId">Identifier of the sale; becomes the source of the movements.</param>
/// <param name="OfflineOrigin">Whether the sale was made offline and must always be accepted.</param>
/// <param name="Lines">Lines of the sale.</param>
public sealed record SaleStockRequest(Guid BranchId, Guid SaleId, bool OfflineOrigin, IReadOnlyList<SaleStockLineRequest> Lines);

/// <summary>
/// Result for one requested line, in request order. <paramref name="UnitCost"/> is the <c>unit_cost_snapshot</c> of the sale line:
/// the weighted average cost in force when the stock left (for variants that do not track stock, the standard cost of the catalog
/// variant, or 0, and <paramref name="StockTracked"/> is false: no movement was written).
/// </summary>
/// <param name="VariantId">Variant sold.</param>
/// <param name="Quantity">Quantity sold.</param>
/// <param name="UnitCost">Unit cost snapshot for the sale line.</param>
/// <param name="StockTracked">Whether a stock movement was written for the line.</param>
public sealed record SaleStockLine(Guid VariantId, decimal Quantity, decimal UnitCost, bool StockTracked);

/// <summary>One variant that could not be served, as listed in the <c>variants</c> extension of an INSUFFICIENT_STOCK problem.</summary>
/// <param name="VariantId">Variant that could not be served.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="Requested">Total quantity requested.</param>
/// <param name="Available">Quantity available.</param>
public sealed record InsufficientStockItem(
    Guid VariantId,
    string Sku,
    [property: QuantityString] decimal Requested,
    [property: QuantityString] decimal Available);

/// <summary>
/// Public API of Inventory for Sales (spec INV-02, implementation plan 4.4). Both operations run in the caller's database
/// transaction (they join the active <c>IDbSession</c> transaction; when none is active they open and commit their own) and
/// publish their events to the outbox in it. They never commit on behalf of an outer transaction: if the caller fails afterwards,
/// everything is rolled back with it.
/// </summary>
public interface IInventoryLedger
{
    /// <summary>
    /// Writes one SALE movement (negative quantity, <c>source_type = SALE</c>, <c>source_id = sale id</c>) per distinct tracked variant,
    /// locking the stock rows in ascending variant id order. Online, if a variant that does not allow negative stock cannot cover the
    /// request, nothing is written and the result fails with INSUFFICIENT_STOCK (the <c>variants</c> extension lists every affected
    /// variant with the available quantity). Offline sales always apply; when that leaves a not-allowed negative balance an OPEN
    /// stock discrepancy and <c>stock.negative_detected</c> are produced. Variants that do not track stock are skipped.
    /// </summary>
    /// <param name="request">The sale and its lines.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One result line per requested line, in order, or INSUFFICIENT_STOCK and other failures.</returns>
    Task<Result<IReadOnlyList<SaleStockLine>>> RecordSaleAsync(SaleStockRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates SALE_VOID movements mirroring the SALE movements of the sale (same quantity, same unit cost). Idempotent: a sale that
    /// was already reversed, or that has no stock movements, succeeds without writing anything.
    /// </summary>
    /// <param name="saleId">The sale whose movements are reversed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the failure that prevented the reversal.</returns>
    Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes one PURCHASE_RECEIPT movement (positive quantity, <c>source_type = GOODS_RECEIPT</c>, <c>source_id = receipt id</c>) per line in the
    /// branch, with the line's unit cost, which recalculates the weighted average cost (INV-01 RN-4). Stock rows are locked in ascending variant
    /// order; low-stock alerts, <c>stock.replenished</c> and <c>stock.movement_recorded</c> come from the same engine as every other movement.
    /// Idempotent: a receipt that already has PURCHASE_RECEIPT movements succeeds without writing again.
    /// </summary>
    /// <param name="request">The receipt and its lines.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the failure that prevented the entry (LINES_REQUIRED, INVALID_QUANTITY, NOT_TRACKED, unknown variant, ...).</returns>
    Task<Result> RecordPurchaseReceiptAsync(PurchaseStockRequest request, CancellationToken cancellationToken = default);
}
