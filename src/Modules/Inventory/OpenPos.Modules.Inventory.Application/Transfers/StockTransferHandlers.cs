// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Transfers;

/// <summary>Handlers of the stock transfer commands and queries (INV-05). Dispatch and receipt go through the <see cref="StockLedgerEngine"/>, one branch per transaction step.</summary>
/// <param name="transfers">Transfer repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="engine">Applies the movements to the ledger.</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="loader">Loads and checks the variants a transfer names.</param>
/// <param name="branches">Checks that the branches exist and are active.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class StockTransferHandlers(
    IStockTransferRepository transfers,
    IStockTransferQueries queries,
    IStockLedgerStore store,
    StockLedgerEngine engine,
    ICatalogReader catalog,
    TrackedVariantLoader loader,
    BranchGate branches,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<GetStockTransferQuery, StockTransferDto>,
    IQueryHandler<ListStockTransfersQuery, CursorPage<StockTransferDto>>,
    ICommandHandler<CreateStockTransferCommand, StockTransferDto>,
    ICommandHandler<ReplaceTransferLinesCommand, StockTransferDto>,
    ICommandHandler<DispatchStockTransferCommand, StockTransferDto>,
    ICommandHandler<ReceiveStockTransferCommand, StockTransferDto>,
    ICommandHandler<CancelStockTransferCommand, StockTransferDto>
{
    private const string SourceType = "STOCK_TRANSFER";

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(GetStockTransferQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } dto ? dto : StockTransferErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockTransferDto>>> Handle(ListStockTransfersQuery query, CancellationToken cancellationToken)
    {
        string? direction = null;
        if (!string.IsNullOrWhiteSpace(query.Direction))
        {
            direction = query.Direction.Trim().ToUpperInvariant();
            if (direction is not ("IN" or "OUT"))
            {
                return StockTransferErrors.InvalidDirection();
            }
        }

        var branch = query.BranchId ?? actor.BranchId;
        if (branch == Guid.Empty)
        {
            branch = null;
        }

        if (direction is not null && branch is null)
        {
            return StockLevelErrors.BranchRequired();
        }

        var status = string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim().ToUpperInvariant();
        return await queries.ListAsync(branch, direction, status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(CreateStockTransferCommand command, CancellationToken cancellationToken)
    {
        if (command.FromBranchId is not { } from || from == Guid.Empty)
        {
            return StockTransferErrors.UnknownBranch("from_branch_id");
        }

        if (command.ToBranchId is not { } to || to == Guid.Empty)
        {
            return StockTransferErrors.UnknownBranch("to_branch_id");
        }

        if (from == to)
        {
            return StockTransferErrors.SameBranch();
        }

        var lines = ToDrafts(command.Lines);
        var gate = await CheckBranchesAsync(from, to, cancellationToken);
        if (gate.IsFailure)
        {
            return gate.Error;
        }

        var variants = await loader.LoadAsync(lines.Select(line => line.VariantId), cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var number = await transfers.NextNumberAsync(cancellationToken);
        var created = StockTransfer.Create(Guid.CreateVersion7(), number, from, to, command.Note, lines);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var transfer = created.Value;
        transfers.Add(transfer);
        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.transfer.created",
                "stock_transfer",
                transfer.Id.ToString(),
                After: new { number = StockTransfer.Format(number), from_branch_id = from, to_branch_id = to, lines = transfer.Lines.Count },
                BranchId: from),
            cancellationToken);
        return (await queries.GetAsync(transfer.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(ReplaceTransferLinesCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var transfer = loaded.Value;
        if (transfer.Status != TransferStatus.Draft)
        {
            return StockTransferErrors.NotEditable("change the lines of", transfer.Status);
        }

        var lines = ToDrafts(command.Lines);
        var variants = await loader.LoadAsync(lines.Select(line => line.VariantId), cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var replaced = transfer.ReplaceLines(lines, clock.UtcNow);
        if (replaced.IsFailure)
        {
            return replaced.Error;
        }

        await store.SaveChangesAsync(cancellationToken);
        return (await queries.GetAsync(transfer.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(DispatchStockTransferCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var transfer = loaded.Value;
        if (transfer.Status != TransferStatus.Draft)
        {
            return StockTransferErrors.NotEditable("dispatch", transfer.Status);
        }

        var gate = await CheckBranchesAsync(transfer.FromBranchId, transfer.ToBranchId, cancellationToken);
        if (gate.IsFailure)
        {
            return gate.Error;
        }

        var code = StockTransfer.Format(transfer.Number);
        var intents = transfer.Lines
            .Select(line => new MovementIntent(line.VariantId, MovementType.TransferOut, -line.QuantitySent, null, SourceType, transfer.Id, null, $"Transfer {code}", line.Id))
            .ToList();
        var prepared = await engine.PrepareAsync(new PostingRequest(transfer.FromBranchId, OfflineOrigin: false, intents), cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var posting = prepared.Value;
        var costs = posting.Movements.ToDictionary(planned => planned.Intent.CorrelationId!.Value, planned => planned.Applied.UnitCost);
        var dispatched = transfer.Dispatch(actor.UserId, clock.UtcNow, costs);
        if (dispatched.IsFailure)
        {
            store.DiscardChanges();
            return dispatched.Error;
        }

        await engine.CommitAsync(posting, cancellationToken);
        var units = transfer.Lines.Sum(line => line.QuantitySent);
        var value = decimal.Round(transfer.Lines.Sum(line => line.QuantitySent * (line.UnitCost ?? 0m)), 4);
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.transfer.dispatched",
                "stock_transfer",
                transfer.Id.ToString(),
                After: new
                {
                    number = code,
                    from_branch_id = transfer.FromBranchId,
                    to_branch_id = transfer.ToBranchId,
                    units,
                    value,
                    lines = transfer.Lines.Select(line => new { line.VariantId, quantity_sent = line.QuantitySent, line.UnitCost }),
                },
                BranchId: transfer.FromBranchId),
            cancellationToken);
        await events.PublishAsync(new StockTransferDispatched(transfer.Id, transfer.Number, transfer.FromBranchId, transfer.ToBranchId, transfer.Lines.Count, units, value), transfer.FromBranchId, cancellationToken);
        return (await queries.GetAsync(transfer.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(ReceiveStockTransferCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var transfer = loaded.Value;
        var planned = transfer.PlanReceipt([.. (command.Lines ?? []).Select(line => new TransferReceiptDraft(line.LineId, line.QuantityReceived))]);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var quantities = planned.Value;
        var code = StockTransfer.Format(transfer.Number);
        var intents = transfer.Lines
            .Where(line => quantities[line.Id] > 0)
            .Select(line => new MovementIntent(line.VariantId, MovementType.TransferIn, quantities[line.Id], line.UnitCost ?? 0m, SourceType, transfer.Id, null, $"Transfer {code}", line.Id))
            .ToList();

        // A receipt of nothing but zeros writes no movement (the engine rejects an empty posting).
        StockPosting? posting = null;
        if (intents.Count > 0)
        {
            var prepared = await engine.PrepareAsync(new PostingRequest(transfer.ToBranchId, OfflineOrigin: false, intents), cancellationToken);
            if (prepared.IsFailure)
            {
                return prepared.Error;
            }

            posting = prepared.Value;
        }

        var received = transfer.Receive(actor.UserId, clock.UtcNow, quantities);
        if (received.IsFailure)
        {
            store.DiscardChanges();
            return received.Error;
        }

        if (posting is null)
        {
            await store.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await engine.CommitAsync(posting, cancellationToken);
        }

        var unitsSent = transfer.Lines.Sum(line => line.QuantitySent);
        var unitsReceived = transfer.Lines.Sum(line => line.QuantityReceived ?? 0m);
        var shortLines = transfer.Lines.Where(line => line.QuantityShort > 0).ToList();
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.transfer.received",
                "stock_transfer",
                transfer.Id.ToString(),
                After: new
                {
                    number = code,
                    from_branch_id = transfer.FromBranchId,
                    to_branch_id = transfer.ToBranchId,
                    units_sent = unitsSent,
                    units_received = unitsReceived,
                    has_discrepancy = transfer.HasDiscrepancy,
                    lines = transfer.Lines.Select(line => new { line.VariantId, quantity_sent = line.QuantitySent, quantity_received = line.QuantityReceived, quantity_short = line.QuantityShort }),
                },
                BranchId: transfer.ToBranchId),
            cancellationToken);
        await events.PublishAsync(new StockTransferReceived(transfer.Id, transfer.Number, transfer.FromBranchId, transfer.ToBranchId, unitsSent, unitsReceived, transfer.HasDiscrepancy), transfer.ToBranchId, cancellationToken);
        if (transfer.HasDiscrepancy)
        {
            var variants = await catalog.GetVariantsAsync([.. shortLines.Select(line => line.VariantId)], cancellationToken);
            var shorts = shortLines
                .Select(line => new TransferShortLine(line.Id, line.VariantId, variants.GetValueOrDefault(line.VariantId)?.Sku ?? string.Empty, line.QuantitySent, line.QuantityReceived ?? 0m, line.QuantityShort ?? 0m))
                .ToList();
            await events.PublishAsync(new StockTransferDiscrepancy(transfer.Id, transfer.Number, transfer.FromBranchId, transfer.ToBranchId, shorts.Sum(line => line.QuantityShort), shorts), transfer.ToBranchId, cancellationToken);
        }

        return (await queries.GetAsync(transfer.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockTransferDto>> Handle(CancelStockTransferCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var transfer = loaded.Value;
        var cancelled = transfer.Cancel(clock.UtcNow);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("inventory.transfer.cancelled", "stock_transfer", transfer.Id.ToString(), After: new { number = StockTransfer.Format(transfer.Number) }, BranchId: transfer.FromBranchId),
            cancellationToken);
        return (await queries.GetAsync(transfer.Id, cancellationToken))!;
    }

    private static List<TransferLineDraft> ToDrafts(IReadOnlyList<TransferLineInput>? lines) =>
        [.. (lines ?? []).Select(line => new TransferLineDraft(line.VariantId, line.Quantity))];

    private async Task<Result<StockTransfer>> LoadAsync(Guid id, int? expectedVersion, CancellationToken cancellationToken)
    {
        var transfer = await transfers.GetForUpdateAsync(id, cancellationToken);
        if (transfer is null)
        {
            return StockTransferErrors.NotFound();
        }

        if (expectedVersion is { } version)
        {
            var check = transfer.EnsureVersion(version);
            if (check.IsFailure)
            {
                return check.Error;
            }
        }

        return transfer;
    }

    private async Task<Result> CheckBranchesAsync(Guid from, Guid to, CancellationToken cancellationToken)
    {
        var origin = await branches.RequireActiveAsync(from, "from_branch_id", cancellationToken);
        return origin.IsFailure ? origin : await branches.RequireActiveAsync(to, "to_branch_id", cancellationToken);
    }
}
