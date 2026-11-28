// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>GET /printers.</summary>
/// <param name="BranchId">Optional branch filter.</param>
public sealed record ListPrintersQuery(Guid? BranchId) : IQuery<IReadOnlyList<PrinterDto>>;
