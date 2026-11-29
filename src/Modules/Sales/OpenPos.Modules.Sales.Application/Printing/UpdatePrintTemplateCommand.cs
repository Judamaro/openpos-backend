// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>PATCH /print-templates/{id} (settings.printing.manage, If-Match).</summary>
/// <param name="Id">The template.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
/// <param name="Name">The new name.</param>
/// <param name="Body">The new body.</param>
/// <param name="IsDefault">The new default flag.</param>
/// <param name="PaperWidth">The new width.</param>
/// <param name="RegisterId">The new register (null clears it when sent).</param>
public sealed record UpdatePrintTemplateCommand(Guid Id, int ExpectedVersion, string? Name, string? Body, bool? IsDefault, int? PaperWidth, Patchable<Guid?> RegisterId) : ICommand<PrintTemplateDto>;
