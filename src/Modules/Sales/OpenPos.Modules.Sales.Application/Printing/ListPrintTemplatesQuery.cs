// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>GET /print-templates.</summary>
/// <param name="Type">Optional type filter.</param>
/// <param name="PaperWidth">Optional width filter.</param>
public sealed record ListPrintTemplatesQuery(string? Type, int? PaperWidth) : IQuery<IReadOnlyList<PrintTemplateDto>>;
