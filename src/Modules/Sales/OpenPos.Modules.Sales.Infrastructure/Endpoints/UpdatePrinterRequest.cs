// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: update printer.</summary>
/// <param name="Name">The name.</param>
/// <param name="ConnectionType">The connection type.</param>
/// <param name="Address">The address.</param>
/// <param name="PaperWidth">58 or 80.</param>
/// <param name="Codepage">The codepage.</param>
/// <param name="Status">ACTIVE or DISABLED.</param>
public sealed record UpdatePrinterRequest(string? Name, string? ConnectionType, Patchable<string?> Address, int? PaperWidth, string? Codepage, string? Status);
