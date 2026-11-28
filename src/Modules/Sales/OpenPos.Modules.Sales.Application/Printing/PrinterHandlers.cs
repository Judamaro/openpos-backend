// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Handlers of the printers CRUD (TIC-01, <c>settings.printing.manage</c>).</summary>
/// <param name="printers">The printers.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="audit">The audit log.</param>
internal sealed class PrinterHandlers(IPrinterRepository printers, ISalesUnitOfWork unitOfWork, IAuditLog audit) :
    IQueryHandler<ListPrintersQuery, IReadOnlyList<PrinterDto>>,
    IQueryHandler<GetPrinterQuery, PrinterDto>,
    ICommandHandler<CreatePrinterCommand, PrinterDto>,
    ICommandHandler<UpdatePrinterCommand, PrinterDto>,
    ICommandHandler<DeletePrinterCommand>
{
    public async Task<Result<IReadOnlyList<PrinterDto>>> Handle(ListPrintersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PrinterDto>>.Success([.. (await printers.ListAsync(query.BranchId, cancellationToken)).Select(PrinterDto.From)]);

    public async Task<Result<PrinterDto>> Handle(GetPrinterQuery query, CancellationToken cancellationToken) =>
        await printers.GetAsync(query.Id, cancellationToken) is { } printer ? PrinterDto.From(printer) : PrintingErrors.PrinterNotFound();

    public async Task<Result<PrinterDto>> Handle(CreatePrinterCommand command, CancellationToken cancellationToken)
    {
        var created = Printer.Create(command.Id, command.BranchId, command.Name, command.ConnectionType, command.Address, command.PaperWidth, command.Codepage);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (command.Id is { } requestedId && await printers.GetAsync(requestedId, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        printers.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("printer.created", "printer", created.Value.Id.ToString(), After: PrinterDto.From(created.Value)), cancellationToken);
        return PrinterDto.From(created.Value);
    }

    public async Task<Result<PrinterDto>> Handle(UpdatePrinterCommand command, CancellationToken cancellationToken)
    {
        var printer = await printers.GetAsync(command.Id, cancellationToken);
        if (printer is null)
        {
            return PrintingErrors.PrinterNotFound();
        }

        var version = printer.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        bool? active = command.Status switch
        {
            null => null,
            var status when status.Equals("ACTIVE", StringComparison.OrdinalIgnoreCase) => true,
            var status when status.Equals("DISABLED", StringComparison.OrdinalIgnoreCase) => false,
            _ => null,
        };
        var before = PrinterDto.From(printer);
        var changed = printer.Update(command.Name, command.ConnectionType, command.Address.Value, command.Address.IsSet, command.PaperWidth, command.Codepage, active);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        unitOfWork.SetExpectedVersion(printer, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var after = PrinterDto.From(printer);
        await audit.RecordAsync(new AuditEntry("printer.updated", "printer", printer.Id.ToString(), Before: before, After: after), cancellationToken);
        return after;
    }

    public async Task<Result> Handle(DeletePrinterCommand command, CancellationToken cancellationToken)
    {
        var printer = await printers.GetAsync(command.Id, cancellationToken);
        if (printer is null)
        {
            return PrintingErrors.PrinterNotFound();
        }

        printers.Remove(printer);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("printer.deleted", "printer", printer.Id.ToString(), Before: PrinterDto.From(printer)), cancellationToken);
        return Result.Success();
    }
}
