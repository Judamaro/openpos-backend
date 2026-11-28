// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>POST /print-templates/{id}/preview: renders the template with a sample sale for the paper and codepage of a printer.</summary>
/// <param name="Id">The template.</param>
/// <param name="PrinterId">The printer to take the codepage from; its width wins over the template's when given.</param>
public sealed record PreviewPrintTemplateQuery(Guid Id, Guid? PrinterId) : IQuery<TemplatePreview>;
