// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>
/// <see cref="IReceiptRenderingService"/>: Mustache (Stubble) to marked-up text, parsed into operations, laid out for the paper width, rendered by the
/// ESC/POS or the text Strategy.
/// </summary>
internal sealed class ReceiptRenderingService : IReceiptRenderingService
{
    private readonly TemplateEngine _engine = new();
    private readonly EscPosTicketRenderer _escPos = new();
    private readonly TextTicketRenderer _text = new();

    /// <inheritdoc />
    public Result<byte[]> RenderEscPos(ReceiptDocument document, string templateBody, PrinterProfile printer, byte[]? logoPng) =>
        Render(ReceiptTemplateData.Build(document), templateBody, printer, _escPos, logoPng);

    /// <inheritdoc />
    public Result<string> RenderText(ReceiptDocument document, string templateBody, PrinterProfile printer)
    {
        var bytes = Render(ReceiptTemplateData.Build(document), templateBody, printer, _text, null);
        return bytes.IsFailure ? bytes.Error : System.Text.Encoding.UTF8.GetString(bytes.Value);
    }

    /// <inheritdoc />
    public Result<TemplatePreview> Preview(string templateType, string templateBody, PrinterProfile printer)
    {
        var data = SampleData.For(templateType);
        var text = Render(data, templateBody, printer, _text, null);
        if (text.IsFailure)
        {
            return text.Error;
        }

        var escpos = Render(data, templateBody, printer, _escPos, null);
        return escpos.IsFailure
            ? escpos.Error
            : new TemplatePreview(printer.Columns, System.Text.Encoding.UTF8.GetString(text.Value), Convert.ToBase64String(escpos.Value));
    }

    private Result<byte[]> Render(Dictionary<string, object?> data, string body, PrinterProfile printer, ITicketRenderer renderer, byte[]? logoPng)
    {
        var rendered = _engine.Render(body, data);
        if (rendered.IsFailure)
        {
            return rendered.Error;
        }

        var laidOut = TicketLayout.Layout(PrintDocumentParser.Parse(rendered.Value), printer.Columns);
        return renderer.Render(laidOut, printer, logoPng);
    }
}
