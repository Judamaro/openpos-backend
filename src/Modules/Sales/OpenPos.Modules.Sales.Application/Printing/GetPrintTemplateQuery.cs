// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>GET /print-templates/{id}.</summary>
/// <param name="Id">The template.</param>
public sealed record GetPrintTemplateQuery(Guid Id) : IQuery<PrintTemplateDto>;
