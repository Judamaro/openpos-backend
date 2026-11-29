// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>POST /printers (settings.printing.manage).</summary>
/// <param name="Id">The client-chosen id.</param>
/// <param name="BranchId">The branch, or null for every branch.</param>
/// <param name="Name">The name.</param>
/// <param name="ConnectionType">The connection type.</param>
/// <param name="Address">The address.</param>
/// <param name="PaperWidth">58 or 80.</param>
/// <param name="Codepage">The codepage.</param>
public sealed record CreatePrinterCommand([property: ClientGeneratedId] Guid? Id, Guid? BranchId, string? Name, string? ConnectionType, string? Address, int PaperWidth, string? Codepage) : ICommand<PrinterDto>;
