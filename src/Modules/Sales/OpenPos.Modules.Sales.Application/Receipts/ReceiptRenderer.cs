// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>Chooses the printer profile and the template of a receipt and renders it in the format the client asked for.</summary>
/// <param name="printers">The printers.</param>
/// <param name="templates">The templates.</param>
/// <param name="rendering">The rendering service.</param>
/// <param name="assets">The asset store (the monochrome logo).</param>
internal sealed class ReceiptRenderer(IPrinterRepository printers, IPrintTemplateRepository templates, IReceiptRenderingService rendering, IAssetStore assets)
{
    /// <summary>The formats a client may ask for.</summary>
    public static readonly IReadOnlySet<string> Formats = new HashSet<string> { "json", "escpos", "text" };

    /// <summary>Renders a receipt.</summary>
    /// <param name="document">The receipt.</param>
    /// <param name="registerId">The register of the sale, to pick its template.</param>
    /// <param name="format">json, escpos or text; null means json.</param>
    /// <param name="printerId">The printer, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The output, or PRINTER_NOT_FOUND / TEMPLATE_INVALID / VALIDATION_FAILED.</returns>
    public async Task<Result<ReceiptOutput>> RenderAsync(ReceiptDocument document, Guid registerId, string? format, Guid? printerId, CancellationToken cancellationToken)
    {
        var chosen = string.IsNullOrWhiteSpace(format) ? "json" : format.Trim().ToLowerInvariant();
        if (!Formats.Contains(chosen))
        {
            return Error.Validation("format", "must be json, escpos or text", "invalid");
        }

        var profile = PrinterProfile.Default;
        if (printerId is { } id)
        {
            var printer = await printers.GetAsync(id, cancellationToken);
            if (printer is null)
            {
                return PrintingErrors.PrinterNotFound();
            }

            profile = new PrinterProfile(printer.PaperWidth, printer.Codepage);
        }

        var template = await templates.FindDefaultAsync(PrintTemplateTypes.Receipt, profile.PaperWidth, registerId, cancellationToken);
        if (template is null)
        {
            return PrintingErrors.TemplateNotFound();
        }

        if (chosen == "json")
        {
            return new ReceiptOutput(document with { Template = new ReceiptTemplateRef(template.Id, template.Name, template.PaperWidth, template.Body) }, null, null);
        }

        if (chosen == "text")
        {
            var text = rendering.RenderText(document, template.Body, profile);
            return text.IsFailure ? text.Error : new ReceiptOutput(null, System.Text.Encoding.UTF8.GetBytes(text.Value), "text/plain; charset=utf-8");
        }

        byte[]? logo = null;
        if (document.Business.LogoMonoAssetId is { } logoId && await assets.OpenAsync(logoId, cancellationToken) is { } content)
        {
            await using (content)
            {
                using var buffer = new MemoryStream();
                await content.Content.CopyToAsync(buffer, cancellationToken);
                logo = buffer.ToArray();
            }
        }

        var bytes = rendering.RenderEscPos(document, template.Body, profile, logo);
        return bytes.IsFailure ? bytes.Error : new ReceiptOutput(null, bytes.Value, "application/octet-stream");
    }
}
