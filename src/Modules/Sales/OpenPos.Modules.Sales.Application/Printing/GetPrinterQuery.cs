// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>GET /printers/{id}.</summary>
/// <param name="Id">The printer.</param>
public sealed record GetPrinterQuery(Guid Id) : IQuery<PrinterDto>;
