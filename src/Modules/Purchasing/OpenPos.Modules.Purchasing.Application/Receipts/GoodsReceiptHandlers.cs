// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Receipts;

/// <summary>Handlers of the goods receipt requests that do not move stock (COM-03): create, replace the lines, cancel, read and list.</summary>
/// <param name="receipts">Receipt repository.</param>
/// <param name="orders">Order repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="unitOfWork">Unit of work of the module.</param>
/// <param name="gate">Checks the supplier and the branch.</param>
/// <param name="variantLoader">Checks the variants of the lines.</param>
/// <param name="proposer">Proposes the cost of a line that states none.</param>
/// <param name="business">Reads the base currency of the business.</param>
/// <param name="permissions">Evaluates the permissions of the caller.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class GoodsReceiptHandlers(
    IGoodsReceiptRepository receipts,
    IPurchaseOrderRepository orders,
    IGoodsReceiptQueries queries,
    IPurchasingUnitOfWork unitOfWork,
    PurchasingGate gate,
    PurchasableVariantLoader variantLoader,
    UnitCostProposer proposer,
    IBusinessSettingsReader business,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock) :
    IQueryHandler<GetGoodsReceiptQuery, GoodsReceiptDto>,
    IQueryHandler<ListGoodsReceiptsQuery, CursorPage<GoodsReceiptDto>>,
    ICommandHandler<CreateGoodsReceiptCommand, GoodsReceiptDto>,
    ICommandHandler<ReplaceReceiptLinesCommand, GoodsReceiptDto>,
    ICommandHandler<CancelGoodsReceiptCommand, GoodsReceiptDto>
{
    /// <inheritdoc />
    public async Task<Result<GoodsReceiptDto>> Handle(GetGoodsReceiptQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } dto ? dto : GoodsReceiptErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<GoodsReceiptDto>>> Handle(ListGoodsReceiptsQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.Trim().ToUpperInvariant();
            if (status is not ("DRAFT" or "POSTED" or "CANCELLED"))
            {
                return GoodsReceiptErrors.InvalidStatusFilter();
            }
        }

        return await queries.ListAsync(query.SupplierId, query.PurchaseOrderId, status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<GoodsReceiptDto>> Handle(CreateGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        var money = await MoneyContext.LoadAsync(business, cancellationToken);
        var receivedAt = command.ReceivedAt ?? clock.UtcNow;
        Result<GoodsReceipt> created;
        if (command.PurchaseOrderId is { } orderId)
        {
            var order = await orders.GetSharedAsync(orderId, cancellationToken);
            if (order is null)
            {
                return GoodsReceiptErrors.UnknownOrder();
            }

            if (!order.IsReceivable)
            {
                return PurchaseOrderErrors.NotReceivable(order.Status);
            }

            var gated = await CheckHeaderAsync(order.SupplierId, order.BranchId, cancellationToken);
            if (gated.IsFailure)
            {
                return gated.Error;
            }

            // No lines at all: receive everything that is still pending, at the cost of the order.
            var lines = command.Lines is null
                ? [.. order.Lines.Where(line => line.Pending > 0).Select(line => new OrderReceiptLineDraft(line.Id, line.Pending, null))]
                : ToOrderDrafts(command.Lines);
            var number = await receipts.NextNumberAsync(cancellationToken);
            created = GoodsReceipt.CreateForOrder(Guid.CreateVersion7(), number, order, command.SupplierInvoiceNumber, receivedAt, command.Note, lines, money.MinorUnits, money.Mode);
        }
        else
        {
            if (!permissions.Has(PermissionCodes.PurchasingReceiptsDirect))
            {
                return GoodsReceiptErrors.DirectNotAllowed();
            }

            if (command.SupplierId is not { } supplierId)
            {
                return GoodsReceiptErrors.SupplierRequired();
            }

            var branchId = command.BranchId ?? actor.BranchId ?? Guid.Empty;
            var gated = await CheckHeaderAsync(supplierId, branchId, cancellationToken);
            if (gated.IsFailure)
            {
                return gated.Error;
            }

            var drafts = await DirectDraftsAsync(supplierId, command.Lines, cancellationToken);
            if (drafts.IsFailure)
            {
                return drafts.Error;
            }

            var number = await receipts.NextNumberAsync(cancellationToken);
            created = GoodsReceipt.CreateDirect(Guid.CreateVersion7(), number, supplierId, branchId, command.SupplierInvoiceNumber, receivedAt, command.Note, drafts.Value, money.MinorUnits, money.Mode);
        }

        if (created.IsFailure)
        {
            return created.Error;
        }

        receipts.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(created.Value.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<GoodsReceiptDto>> Handle(ReplaceReceiptLinesCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var receipt = loaded.Value;
        if (receipt.Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("change the lines of", receipt.Status);
        }

        var money = await MoneyContext.LoadAsync(business, cancellationToken);
        Result replaced;
        if (receipt.PurchaseOrderId is { } orderId)
        {
            var order = await orders.GetSharedAsync(orderId, cancellationToken);
            replaced = order is null
                ? GoodsReceiptErrors.UnknownOrder()
                : receipt.ReplaceOrderLines(order, ToOrderDrafts(command.Lines ?? []), money.MinorUnits, money.Mode, clock.UtcNow);
        }
        else
        {
            var drafts = await DirectDraftsAsync(receipt.SupplierId, command.Lines, cancellationToken);
            replaced = drafts.IsFailure ? drafts.Error : receipt.ReplaceDirectLines(drafts.Value, money.MinorUnits, money.Mode, clock.UtcNow);
        }

        if (replaced.IsFailure)
        {
            return replaced.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(receipt.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<GoodsReceiptDto>> Handle(CancelGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var cancelled = loaded.Value.Cancel(clock.UtcNow);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(command.Id, cancellationToken))!;
    }

    private static List<OrderReceiptLineDraft> ToOrderDrafts(IReadOnlyList<ReceiptLineInput> lines) =>
        [.. lines.Select(line => new OrderReceiptLineDraft(line.PoLineId ?? Guid.Empty, line.Quantity, line.UnitCost))];

    private async Task<Result> CheckHeaderAsync(Guid supplierId, Guid branchId, CancellationToken cancellationToken)
    {
        var supplier = await gate.RequireActiveSupplierAsync(supplierId, "supplier_id", cancellationToken);
        return supplier.IsFailure ? supplier : await gate.RequireActiveBranchAsync(branchId, "branch_id", cancellationToken);
    }

    /// <summary>Checks the variants of a direct receipt and fills the cost of the lines that state none.</summary>
    private async Task<Result<IReadOnlyList<ReceiptLineDraft>>> DirectDraftsAsync(Guid supplierId, IReadOnlyList<ReceiptLineInput>? lines, CancellationToken cancellationToken)
    {
        var inputs = lines ?? [];
        if (inputs.Count is 0 or > GoodsReceipt.MaxLines)
        {
            return GoodsReceiptErrors.LinesOutOfRange(GoodsReceipt.MaxLines);
        }

        var variants = await variantLoader.LoadAsync([.. inputs.Select(line => line.VariantId ?? Guid.Empty)], cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var needCost = inputs.Where(line => line.UnitCost is null).Select(line => line.VariantId!.Value).Distinct().ToArray();
        var supplierCosts = await proposer.SupplierCostsAsync(supplierId, needCost, cancellationToken);
        return Result<IReadOnlyList<ReceiptLineDraft>>.Success(
            [.. inputs.Select(line => new ReceiptLineDraft(line.VariantId!.Value, line.Quantity, UnitCostProposer.Pick(line.UnitCost, supplierCosts.TryGetValue(line.VariantId.Value, out var last) ? last : null, variants.Value[line.VariantId.Value])))]);
    }

    private async Task<Result<GoodsReceipt>> LoadAsync(Guid id, int? expectedVersion, CancellationToken cancellationToken)
    {
        var receipt = await receipts.GetForUpdateAsync(id, cancellationToken);
        if (receipt is null)
        {
            return GoodsReceiptErrors.NotFound();
        }

        if (expectedVersion is { } version)
        {
            var check = receipt.EnsureVersion(version);
            if (check.IsFailure)
            {
                return check.Error;
            }
        }

        return receipt;
    }
}
