// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>POST /print-templates (settings.printing.manage); TEMPLATE_INVALID carries the line and column of a syntax problem.</summary>
/// <param name="Id">The client-chosen id.</param>
/// <param name="Type">The type.</param>
/// <param name="Name">The name.</param>
/// <param name="Body">The body.</param>
/// <param name="IsDefault">Whether it is the default.</param>
/// <param name="PaperWidth">58 or 80.</param>
/// <param name="RegisterId">The register, or null for every register.</param>
public sealed record CreatePrintTemplateCommand([property: ClientGeneratedId] Guid? Id, string? Type, string? Name, string? Body, bool IsDefault, int PaperWidth, Guid? RegisterId) : ICommand<PrintTemplateDto>;
