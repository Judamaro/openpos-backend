// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: print status.</summary>
/// <param name="Status">PRINTED or FAILED.</param>
/// <param name="Error">What went wrong.</param>
/// <param name="PrinterId">The printer.</param>
public sealed record PrintStatusRequest(string? Status, string? Error, Guid? PrinterId);
