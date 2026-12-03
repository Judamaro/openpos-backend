// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Orders;

/// <summary>Handlers of the purchase order requests (COM-02): create, edit, approve, cancel, close, read and list.</summary>
/// <param name="orders">Order repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="unitOfWork">Unit of work of the module.</param>
/// <param name="gate">Checks the supplier and the branch.</param>
/// <param name="variantLoader">Checks the variants of the lines.</param>
/// <param name="proposer">Proposes the cost of a line that states none.</param>
/// <param name="business">Reads the base currency of the business.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class PurchaseOrderHandlers(
    IPurchaseOrderRepository orders,
    IPurchaseOrderQueries queries,
    IPurchasingUnitOfWork unitOfWork,
    PurchasingGate gate,
    PurchasableVariantLoader variantLoader,
    UnitCostProposer proposer,
    IBusinessSettingsReader business,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDto>,
    IQueryHandler<ListPurchaseOrdersQuery, CursorPage<PurchaseOrderDto>>,
    ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDto>,
    ICommandHandler<UpdatePurchaseOrderCommand, PurchaseOrderDto>,
    ICommandHandler<ReplacePurchaseLinesCommand, PurchaseOrderDto>,
    ICommandHandler<ApprovePurchaseOrderCommand, PurchaseOrderDto>,
    ICommandHandler<CancelPurchaseOrderCommand, PurchaseOrderDto>,
    ICommandHandler<ClosePurchaseOrderCommand, PurchaseOrderDto>
{
    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(GetPurchaseOrderQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } dto ? dto : PurchaseOrderErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<PurchaseOrderDto>>> Handle(ListPurchaseOrdersQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (PurchaseOrderStatuses.Parse(query.Status) is not { } parsed)
            {
                return PurchaseOrderErrors.InvalidStatusFilter();
            }

            status = PurchaseOrderStatuses.ToWire(parsed);
        }

        return await queries.ListAsync(query.SupplierId, query.BranchId, status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(CreatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var supplierId = command.SupplierId ?? Guid.Empty;
        var branchId = command.BranchId ?? actor.BranchId ?? Guid.Empty;
        var gated = await CheckHeaderAsync(supplierId, branchId, "supplier_id", "branch_id", cancellationToken);
        if (gated.IsFailure)
        {
            return gated.Error;
        }

        var money = await MoneyContext.LoadAsync(business, cancellationToken);
        var drafts = await DraftsAsync(supplierId, command.Lines, cancellationToken);
        if (drafts.IsFailure)
        {
            return drafts.Error;
        }

        var number = await orders.NextNumberAsync(cancellationToken);
        var created = PurchaseOrder.Create(Guid.CreateVersion7(), number, supplierId, branchId, command.ExpectedAt, command.Note, money.Currency, money.MinorUnits, money.Mode, drafts.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        orders.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(created.Value.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(UpdatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var order = loaded.Value;
        if (order.Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("edit", order.Status);
        }

        var gated = await CheckHeaderAsync(command.SupplierId ?? order.SupplierId, command.BranchId ?? order.BranchId, "supplier_id", "branch_id", cancellationToken);
        if (gated.IsFailure)
        {
            return gated.Error;
        }

        var updated = order.UpdateHeader(command.SupplierId, command.BranchId, command.ExpectedAt, command.Note, clock.UtcNow);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(order.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(ReplacePurchaseLinesCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var order = loaded.Value;
        if (order.Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("change the lines of", order.Status);
        }

        var drafts = await DraftsAsync(order.SupplierId, command.Lines, cancellationToken);
        if (drafts.IsFailure)
        {
            return drafts.Error;
        }

        var money = await MoneyContext.LoadAsync(business, cancellationToken);
        var replaced = order.ReplaceLines(drafts.Value, money.MinorUnits, money.Mode, clock.UtcNow);
        if (replaced.IsFailure)
        {
            return replaced.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(order.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(ApprovePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var order = loaded.Value;
        if (order.Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("approve", order.Status);
        }

        var gated = await CheckHeaderAsync(order.SupplierId, order.BranchId, "supplier_id", "branch_id", cancellationToken);
        if (gated.IsFailure)
        {
            return gated.Error;
        }

        var approved = order.Approve(actor.UserId, clock.UtcNow);
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "purchasing.order.approved",
                "purchase_order",
                order.Id.ToString(),
                After: new { number = PurchaseOrder.Format(order.Number), supplier_id = order.SupplierId, branch_id = order.BranchId, subtotal = order.Subtotal, lines = order.Lines.Count },
                BranchId: order.BranchId),
            cancellationToken);
        await events.PublishAsync(new PurchaseOrderApproved(order.Id, order.Number, order.SupplierId, order.BranchId, order.Subtotal, order.Lines.Count), order.BranchId, cancellationToken);
        return (await queries.GetAsync(order.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(CancelPurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var order = loaded.Value;
        var cancelled = order.Cancel(clock.UtcNow);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("purchasing.order.cancelled", "purchase_order", order.Id.ToString(), After: new { number = PurchaseOrder.Format(order.Number) }, BranchId: order.BranchId),
            cancellationToken);
        return (await queries.GetAsync(order.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<PurchaseOrderDto>> Handle(ClosePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var order = loaded.Value;
        var closed = order.Close(actor.UserId, clock.UtcNow);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        var pending = order.Lines.Where(line => line.Pending > 0).ToList();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "purchasing.order.closed",
                "purchase_order",
                order.Id.ToString(),
                After: new { number = PurchaseOrder.Format(order.Number), pending = pending.Select(line => new { line.VariantId, pending = line.Pending }) },
                BranchId: order.BranchId),
            cancellationToken);
        await events.PublishAsync(new PurchaseOrderClosed(order.Id, order.Number, order.SupplierId, order.BranchId, pending.Count), order.BranchId, cancellationToken);
        return (await queries.GetAsync(order.Id, cancellationToken))!;
    }

    private async Task<Result> CheckHeaderAsync(Guid supplierId, Guid branchId, string supplierField, string branchField, CancellationToken cancellationToken)
    {
        var supplier = await gate.RequireActiveSupplierAsync(supplierId, supplierField, cancellationToken);
        return supplier.IsFailure ? supplier : await gate.RequireActiveBranchAsync(branchId, branchField, cancellationToken);
    }

    /// <summary>Checks the variants and fills the cost of the lines that state none.</summary>
    private async Task<Result<IReadOnlyList<PurchaseLineDraft>>> DraftsAsync(Guid supplierId, IReadOnlyList<PurchaseLineInput>? lines, CancellationToken cancellationToken)
    {
        var inputs = lines ?? [];
        if (inputs.Count is 0 or > PurchaseOrder.MaxLines)
        {
            return PurchaseOrderErrors.LinesOutOfRange(PurchaseOrder.MaxLines);
        }

        var variants = await variantLoader.LoadAsync([.. inputs.Select(line => line.VariantId)], cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var needCost = inputs.Where(line => line.UnitCost is null).Select(line => line.VariantId).Distinct().ToArray();
        var supplierCosts = await proposer.SupplierCostsAsync(supplierId, needCost, cancellationToken);
        return Result<IReadOnlyList<PurchaseLineDraft>>.Success(
            [.. inputs.Select(line => new PurchaseLineDraft(line.VariantId, line.QuantityOrdered, UnitCostProposer.Pick(line.UnitCost, supplierCosts.TryGetValue(line.VariantId, out var last) ? last : null, variants.Value[line.VariantId])))]);
    }

    private async Task<Result<PurchaseOrder>> LoadAsync(Guid id, int? expectedVersion, CancellationToken cancellationToken)
    {
        var order = await orders.GetForUpdateAsync(id, cancellationToken);
        if (order is null)
        {
            return PurchaseOrderErrors.NotFound();
        }

        if (expectedVersion is { } version)
        {
            var check = order.EnsureVersion(version);
            if (check.IsFailure)
            {
                return check.Error;
            }
        }

        return order;
    }
}
