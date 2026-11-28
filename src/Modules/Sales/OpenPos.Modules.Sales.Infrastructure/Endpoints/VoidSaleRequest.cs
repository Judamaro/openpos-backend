// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: void sale.</summary>
/// <param name="ReasonCode">The reason from the catalog.</param>
/// <param name="Note">A free note.</param>
public sealed record VoidSaleRequest(string? ReasonCode, string? Note);
