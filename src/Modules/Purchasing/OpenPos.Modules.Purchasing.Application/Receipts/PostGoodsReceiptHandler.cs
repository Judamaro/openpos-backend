// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Receipts;

/// <summary>
/// Posts a goods receipt (COM-03 RN-4, RN-6, RN-7) in the transaction of the request: the order row is locked first (so two receipts against the same order
/// line cannot both pass the over-receipt check), the stock entries go through the Inventory contract (the same engine as any other movement), then the
/// order quantities and status, the supplier last cost, the audit entries and the event.
/// </summary>
/// <param name="receipts">Receipt repository.</param>
/// <param name="orders">Order repository.</param>
/// <param name="supplierProducts">Supplier product repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="unitOfWork">Unit of work of the module.</param>
/// <param name="gate">Checks the supplier and the branch.</param>
/// <param name="variantLoader">Checks the variants of the lines.</param>
/// <param name="ledger">Writes the stock entries (Inventory contract).</param>
/// <param name="permissions">Evaluates the permissions and the override of the caller.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class PostGoodsReceiptHandler(
    IGoodsReceiptRepository receipts,
    IPurchaseOrderRepository orders,
    ISupplierProductRepository supplierProducts,
    IGoodsReceiptQueries queries,
    IPurchasingUnitOfWork unitOfWork,
    PurchasingGate gate,
    PurchasableVariantLoader variantLoader,
    IInventoryLedger ledger,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<PostGoodsReceiptCommand, GoodsReceiptDto>
{
    /// <inheritdoc />
    public async Task<Result<GoodsReceiptDto>> Handle(PostGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        // Lock order: order, then receipt, then stock rows, then the variant locks of the supplier products. Everything that touches the order queues on its row.
        var (orderId, exists) = await receipts.PeekAsync(command.Id, cancellationToken);
        if (!exists)
        {
            return GoodsReceiptErrors.NotFound();
        }

        PurchaseOrder? order = null;
        if (orderId is { } lockedOrderId)
        {
            order = await orders.GetForUpdateAsync(lockedOrderId, cancellationToken);
            if (order is null)
            {
                return GoodsReceiptErrors.UnknownOrder();
            }
        }

        var receipt = await receipts.GetForUpdateAsync(command.Id, cancellationToken);
        if (receipt is null)
        {
            return GoodsReceiptErrors.NotFound();
        }

        if (command.ExpectedVersion is { } expected)
        {
            var version = receipt.EnsureVersion(expected);
            if (version.IsFailure)
            {
                return version.Error;
            }
        }

        if (receipt.Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("post", receipt.Status);
        }

        var supplier = await gate.RequireActiveSupplierAsync(receipt.SupplierId, "supplier_id", cancellationToken);
        if (supplier.IsFailure)
        {
            return supplier.Error;
        }

        var branch = await gate.RequireActiveBranchAsync(receipt.BranchId, "branch_id", cancellationToken);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var received = receipt.ReceivedLines();
        Guid? authorizedBy = null;
        IReadOnlyList<OverReceiptLine> over = [];
        if (order is not null)
        {
            var check = order.CheckReceipt(receipt.OrderQuantities());
            if (check.IsFailure)
            {
                return check.Error;
            }

            over = check.Value;
            if (over.Count > 0)
            {
                var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.PurchasingReceiptsOverReceive, cancellationToken);
                if (decision.IsFailure)
                {
                    return decision.Error.Code == ErrorCodes.Forbidden ? GoodsReceiptErrors.OverReceiptNotAllowed(over) : decision.Error;
                }

                authorizedBy = decision.Value.ViaOverride ? decision.Value.AuthorizedBy : actor.UserId;
            }
        }

        var now = clock.UtcNow;
        var posted = receipt.Post(actor.UserId, authorizedBy, now);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        var variants = await variantLoader.LoadAsync([.. received.Select(line => line.VariantId)], cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var stock = await ledger.RecordPurchaseReceiptAsync(
            new PurchaseStockRequest(receipt.BranchId, receipt.Id, [.. received.Select(line => new PurchaseStockLineRequest(line.VariantId, line.Quantity, line.UnitCost))]),
            cancellationToken);
        if (stock.IsFailure)
        {
            return stock.Error;
        }

        if (order is not null)
        {
            var applied = order.ApplyReceipt(receipt.OrderQuantities());
            if (applied.IsFailure)
            {
                return applied.Error;
            }
        }

        await UpdateSupplierCostsAsync(receipt, received, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var code = GoodsReceipt.Format(receipt.Number);
        await audit.RecordAsync(
            new AuditEntry(
                "purchasing.receipt.posted",
                "goods_receipt",
                receipt.Id.ToString(),
                After: new
                {
                    number = code,
                    supplier_id = receipt.SupplierId,
                    branch_id = receipt.BranchId,
                    purchase_order_id = receipt.PurchaseOrderId,
                    total = receipt.Total,
                    lines = received.Select(line => new { line.VariantId, quantity = line.Quantity, unit_cost = line.UnitCost }),
                },
                BranchId: receipt.BranchId),
            cancellationToken);
        if (over.Count > 0)
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "purchasing.receipt.over_received",
                    "goods_receipt",
                    receipt.Id.ToString(),
                    After: new { number = code, purchase_order_id = receipt.PurchaseOrderId, lines = over.Select(line => new { po_line_id = line.PoLineId, line.VariantId, pending = line.Pending, received = line.Received, excess = line.Excess }) },
                    AuthorizedBy: actor.OverrideGrant?.AuthorizedBy,
                    BranchId: receipt.BranchId),
                cancellationToken);
        }

        await events.PublishAsync(
            new PurchaseReceiptPosted(
                receipt.Id,
                receipt.Number,
                receipt.SupplierId,
                receipt.BranchId,
                receipt.PurchaseOrderId,
                receipt.Total,
                [.. received.Select(line => new PurchaseReceiptLine(line.VariantId, line.Quantity, line.UnitCost))]),
            receipt.BranchId,
            cancellationToken);
        return (await queries.GetAsync(receipt.Id, cancellationToken))!;
    }

    /// <summary>COM-03 RN-6: the last cost of the supplier for each variant received; the relation is created when it does not exist.</summary>
    private async Task UpdateSupplierCostsAsync(GoodsReceipt receipt, IReadOnlyList<GoodsReceiptLine> received, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var variantIds = received.Select(line => line.VariantId).Distinct().Order().ToArray();
        await supplierProducts.LockVariantsAsync(variantIds, cancellationToken);
        var existing = (await supplierProducts.FindAsync(receipt.SupplierId, variantIds, cancellationToken)).ToDictionary(product => product.VariantId);
        foreach (var line in received)
        {
            if (existing.TryGetValue(line.VariantId, out var product))
            {
                product.RecordCost(line.UnitCost, now);
            }
            else
            {
                var created = SupplierProduct.FromReceipt(receipt.SupplierId, line.VariantId, line.UnitCost, now);
                supplierProducts.Add(created);
                existing[line.VariantId] = created;
            }
        }
    }
}
