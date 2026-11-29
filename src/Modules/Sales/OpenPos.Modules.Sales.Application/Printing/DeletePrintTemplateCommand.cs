// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>DELETE /print-templates/{id} (settings.printing.manage).</summary>
/// <param name="Id">The template.</param>
public sealed record DeletePrintTemplateCommand(Guid Id) : ICommand;
