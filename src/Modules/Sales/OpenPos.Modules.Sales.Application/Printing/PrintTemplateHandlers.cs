// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Handlers of the print templates CRUD and of the preview (TIC-01, <c>settings.printing.manage</c>).</summary>
/// <param name="templates">The templates.</param>
/// <param name="printers">The printers.</param>
/// <param name="renderer">The renderer.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="audit">The audit log.</param>
internal sealed class PrintTemplateHandlers(
    IPrintTemplateRepository templates,
    IPrinterRepository printers,
    IReceiptRenderingService renderer,
    ISalesUnitOfWork unitOfWork,
    IAuditLog audit) :
    IQueryHandler<ListPrintTemplatesQuery, IReadOnlyList<PrintTemplateDto>>,
    IQueryHandler<GetPrintTemplateQuery, PrintTemplateDto>,
    ICommandHandler<CreatePrintTemplateCommand, PrintTemplateDto>,
    ICommandHandler<UpdatePrintTemplateCommand, PrintTemplateDto>,
    ICommandHandler<DeletePrintTemplateCommand>,
    IQueryHandler<PreviewPrintTemplateQuery, TemplatePreview>
{
    public async Task<Result<IReadOnlyList<PrintTemplateDto>>> Handle(ListPrintTemplatesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PrintTemplateDto>>.Success([.. (await templates.ListAsync(query.Type?.Trim().ToUpperInvariant(), query.PaperWidth, cancellationToken)).Select(PrintTemplateDto.From)]);

    public async Task<Result<PrintTemplateDto>> Handle(GetPrintTemplateQuery query, CancellationToken cancellationToken) =>
        await templates.GetAsync(query.Id, cancellationToken) is { } template ? PrintTemplateDto.From(template) : PrintingErrors.TemplateNotFound();

    public async Task<Result<PrintTemplateDto>> Handle(CreatePrintTemplateCommand command, CancellationToken cancellationToken)
    {
        var created = PrintTemplate.Create(command.Id, command.Type, command.Name, command.Body, command.IsDefault, command.PaperWidth, command.RegisterId);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (command.Id is { } requestedId && await templates.GetAsync(requestedId, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        var template = created.Value;
        if (template.IsDefault)
        {
            await templates.ClearOtherDefaultsAsync(template, cancellationToken);
        }

        templates.Add(template);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("print_template.created", "print_template", template.Id.ToString(), After: new { template.Id, template.Type, template.Name, template.PaperWidth, template.IsDefault }), cancellationToken);
        return PrintTemplateDto.From(template);
    }

    public async Task<Result<PrintTemplateDto>> Handle(UpdatePrintTemplateCommand command, CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(command.Id, cancellationToken);
        if (template is null)
        {
            return PrintingErrors.TemplateNotFound();
        }

        var version = template.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var changed = template.Update(command.Name, command.Body, command.IsDefault, command.PaperWidth, command.RegisterId.Value, command.RegisterId.IsSet);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (template.IsDefault)
        {
            await templates.ClearOtherDefaultsAsync(template, cancellationToken);
        }

        unitOfWork.SetExpectedVersion(template, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("print_template.updated", "print_template", template.Id.ToString(), After: new { template.Id, template.Type, template.Name, template.PaperWidth, template.IsDefault }), cancellationToken);
        return PrintTemplateDto.From(template);
    }

    public async Task<Result> Handle(DeletePrintTemplateCommand command, CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(command.Id, cancellationToken);
        if (template is null)
        {
            return PrintingErrors.TemplateNotFound();
        }

        templates.Remove(template);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("print_template.deleted", "print_template", template.Id.ToString(), Before: new { template.Id, template.Type, template.Name }), cancellationToken);
        return Result.Success();
    }

    public async Task<Result<TemplatePreview>> Handle(PreviewPrintTemplateQuery query, CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(query.Id, cancellationToken);
        if (template is null)
        {
            return PrintingErrors.TemplateNotFound();
        }

        var profile = new PrinterProfile(template.PaperWidth, PrintTemplateTypes.DefaultCodepage);
        if (query.PrinterId is { } printerId)
        {
            var printer = await printers.GetAsync(printerId, cancellationToken);
            if (printer is null)
            {
                return PrintingErrors.PrinterNotFound();
            }

            profile = new PrinterProfile(printer.PaperWidth, printer.Codepage);
        }

        return renderer.Preview(template.Type, template.Body, profile);
    }
}
