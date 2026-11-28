// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>PATCH /printers/{id} (settings.printing.manage, If-Match).</summary>
/// <param name="Id">The printer.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
/// <param name="Name">The new name.</param>
/// <param name="ConnectionType">The new connection type.</param>
/// <param name="Address">The new address (null clears it when sent).</param>
/// <param name="PaperWidth">The new width.</param>
/// <param name="Codepage">The new codepage.</param>
/// <param name="Status">ACTIVE or DISABLED.</param>
public sealed record UpdatePrinterCommand(Guid Id, int ExpectedVersion, string? Name, string? ConnectionType, Patchable<string?> Address, int? PaperWidth, string? Codepage, string? Status) : ICommand<PrinterDto>;
