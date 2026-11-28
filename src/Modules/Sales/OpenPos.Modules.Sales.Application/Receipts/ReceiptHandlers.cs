// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>Handlers of the receipt of a sale: read (TIC-01), print status (TIC-01 RN-5) and reprint (TIC-03).</summary>
internal sealed class ReceiptHandlers(
    ISaleRepository sales,
    SaleLocker locker,
    ISalesQueries queries,
    ISalesUnitOfWork unitOfWork,
    IPrinterRepository printers,
    ReceiptBuilder builder,
    ReceiptRenderer renderer,
    ICashSessionGateway cash,
    ITerminalDirectory terminals,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IAuditLog audit,
    IClock clock,
    IEventBus events) :
    IQueryHandler<GetReceiptQuery, ReceiptOutput>,
    ICommandHandler<ReprintSaleCommand, ReceiptOutput>,
    ICommandHandler<ReportPrintStatusCommand, PrintStatusDto>
{
    public async Task<Result<ReceiptOutput>> Handle(GetReceiptQuery query, CancellationToken cancellationToken)
    {
        var sale = await sales.GetAsync(query.SaleId, cancellationToken);
        if (sale is null)
        {
            return SaleErrors.SaleNotFound();
        }

        var document = await builder.BuildAsync(sale, cancellationToken);
        return document.IsFailure
            ? document.Error
            : await renderer.RenderAsync(document.Value, sale.RegisterId, query.Format, query.PrinterId, cancellationToken);
    }

    public async Task<Result<ReceiptOutput>> Handle(ReprintSaleCommand command, CancellationToken cancellationToken)
    {
        var loaded = await locker.LoadLockedAsync(command.SaleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var allowed = await EnsureCanReprintAsync(sale, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var document = await builder.BuildAsync(sale, cancellationToken);
        if (document.IsFailure)
        {
            return document.Error;
        }

        var now = clock.UtcNow;
        var counted = sale.RegisterReprint(now);
        if (counted.IsFailure)
        {
            return counted.Error;
        }

        var copy = document.Value with { IsCopy = true, ReprintNumber = counted.Value, ReprintedAt = now };
        var rendered = await renderer.RenderAsync(copy, sale.RegisterId, command.Format, command.PrinterId, cancellationToken);
        if (rendered.IsFailure)
        {
            return rendered.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("sale.receipt.reprinted", "sale", sale.Id.ToString(), After: new { sale.TicketNumber, reprint_number = counted.Value, status = sale.Status.ToString().ToUpperInvariant() }, BranchId: sale.BranchId),
            cancellationToken);
        await events.PublishAsync(new ReceiptReprinted(sale.Id, sale.TicketNumber!, sale.BranchId, counted.Value, actor.UserId, now), sale.BranchId, cancellationToken);
        return rendered;
    }

    public async Task<Result<PrintStatusDto>> Handle(ReportPrintStatusCommand command, CancellationToken cancellationToken)
    {
        var status = command.Status!.Trim().ToUpperInvariant();
        if (command.PrinterId is { } printerId && await printers.GetAsync(printerId, cancellationToken) is null)
        {
            return PrintingErrors.PrinterNotFound();
        }

        var loaded = await locker.LoadLockedAsync(command.SaleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var changed = sale.SetPrintStatus(status, clock.UtcNow);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (status == PrintStatuses.Printed)
        {
            await events.PublishAsync(new ReceiptPrinted(sale.Id, sale.TicketNumber!, sale.BranchId, command.PrinterId), sale.BranchId, cancellationToken);
        }
        else
        {
            await events.PublishAsync(new ReceiptPrintFailed(sale.Id, sale.TicketNumber!, sale.BranchId, command.PrinterId, command.Error), sale.BranchId, cancellationToken);
        }

        return new PrintStatusDto(sale.Id, sale.TicketNumber!, sale.Status, sale.PrintStatus, sale.Version);
    }

    /// <summary>
    /// TIC-03 RN-3: <c>sales.receipt.reprint</c>, or the last sale of the open session of the cashier's register (a cashier may always get a copy
    /// of the ticket he just printed).
    /// </summary>
    private async Task<Result> EnsureCanReprintAsync(Sale sale, CancellationToken cancellationToken)
    {
        if (permissions.Has(PermissionCodes.SalesReceiptReprint))
        {
            return Result.Success();
        }

        if (actor.TerminalId is { } terminalId && await terminals.GetAsync(terminalId, cancellationToken) is { IsActive: true } terminal)
        {
            var current = await cash.GetOpenSessionForRegisterAsync(terminal.RegisterId, cancellationToken);
            if (current is not null && current.Id == sale.CashSessionId && await queries.GetLastCompletedSaleIdAsync(current.Id, cancellationToken) == sale.Id)
            {
                return Result.Success();
            }
        }

        return Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.SalesReceiptReprint);
    }
}
