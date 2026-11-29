// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Response model: printer.</summary>
/// <param name="Id">The id.</param>
/// <param name="BranchId">The branch, or null for every branch.</param>
/// <param name="Name">The name.</param>
/// <param name="ConnectionType">USB, NETWORK, BLUETOOTH, SERIAL or BROWSER.</param>
/// <param name="Address">The address.</param>
/// <param name="PaperWidth">58 or 80 mm.</param>
/// <param name="Columns">32 or 48.</param>
/// <param name="Codepage">The codepage.</param>
/// <param name="Status">ACTIVE or DISABLED.</param>
/// <param name="Version">The version.</param>
public sealed record PrinterDto(Guid Id, Guid? BranchId, string Name, string ConnectionType, string? Address, int PaperWidth, int Columns, string Codepage, string Status, int Version) : IVersioned
{
    /// <summary>Maps a printer.</summary>
    /// <param name="printer">The printer.</param>
    /// <returns>The DTO.</returns>
    public static PrinterDto From(Printer printer) =>
        new(printer.Id, printer.BranchId, printer.Name, printer.ConnectionType, printer.Address, printer.PaperWidth, printer.Columns, printer.Codepage, printer.IsActive ? "ACTIVE" : "DISABLED", printer.Version);
}
