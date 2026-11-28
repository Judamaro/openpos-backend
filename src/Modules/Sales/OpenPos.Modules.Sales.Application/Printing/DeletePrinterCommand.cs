// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>DELETE /printers/{id} (settings.printing.manage).</summary>
/// <param name="Id">The printer.</param>
public sealed record DeletePrinterCommand(Guid Id) : ICommand;
