// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>
/// Turns the neutral receipt and a Mustache template into what a printer takes (Strategy: ESC/POS bytes or plain text). Implemented in
/// Infrastructure with Stubble; the Application layer knows nothing about the template engine.
/// </summary>
public interface IReceiptRenderingService
{
    /// <summary>Renders ESC/POS: wrapped to the columns of the paper, encoded in the codepage of the printer, with GS V cut and ESC p drawer.</summary>
    /// <param name="document">The receipt.</param>
    /// <param name="templateBody">The Mustache body.</param>
    /// <param name="printer">The paper width and codepage.</param>
    /// <param name="logoPng">The monochrome logo, if any.</param>
    /// <returns>The bytes, or TEMPLATE_INVALID.</returns>
    Result<byte[]> RenderEscPos(ReceiptDocument document, string templateBody, PrinterProfile printer, byte[]? logoPng);

    /// <summary>Renders plain text (UTF-8), the same layout without control codes.</summary>
    /// <param name="document">The receipt.</param>
    /// <param name="templateBody">The Mustache body.</param>
    /// <param name="printer">The paper width and codepage.</param>
    /// <returns>The text, or TEMPLATE_INVALID.</returns>
    Result<string> RenderText(ReceiptDocument document, string templateBody, PrinterProfile printer);

    /// <summary>Renders a template of any type with sample data.</summary>
    /// <param name="templateType">The template type.</param>
    /// <param name="templateBody">The Mustache body.</param>
    /// <param name="printer">The paper width and codepage.</param>
    /// <returns>The preview, or TEMPLATE_INVALID.</returns>
    Result<TemplatePreview> Preview(string templateType, string templateBody, PrinterProfile printer);
}
