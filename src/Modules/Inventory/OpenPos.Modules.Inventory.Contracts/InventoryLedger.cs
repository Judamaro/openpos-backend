// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>One line of a sale as Inventory needs it: the variant and the positive quantity sold.</summary>
public sealed record SaleStockLineRequest(Guid VariantId, decimal Quantity);

/// <summary>The stock effect of one sale (INV-02). <paramref name="OfflineOrigin"/> sales are always accepted.</summary>
public sealed record SaleStockRequest(Guid BranchId, Guid SaleId, bool OfflineOrigin, IReadOnlyList<SaleStockLineRequest> Lines);

/// <summary>
/// Result for one requested line, in request order. <paramref name="UnitCost"/> is the <c>unit_cost_snapshot</c> of the sale line:
/// the weighted average cost in force when the stock left (for variants that do not track stock, the standard cost of the catalog
/// variant, or 0, and <paramref name="StockTracked"/> is false: no movement was written).
/// </summary>
public sealed record SaleStockLine(Guid VariantId, decimal Quantity, decimal UnitCost, bool StockTracked);

/// <summary>One variant that could not be served, as listed in the <c>variants</c> extension of an INSUFFICIENT_STOCK problem.</summary>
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
    Task<Result<IReadOnlyList<SaleStockLine>>> RecordSaleAsync(SaleStockRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates SALE_VOID movements mirroring the SALE movements of the sale (same quantity, same unit cost). Idempotent: a sale that
    /// was already reversed, or that has no stock movements, succeeds without writing anything.
    /// </summary>
    Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default);
}
