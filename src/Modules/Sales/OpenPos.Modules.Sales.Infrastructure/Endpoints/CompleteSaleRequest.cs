// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: complete sale.</summary>
/// <param name="Payments">The payments.</param>
/// <param name="Print">Hint that the client prints now.</param>
/// <param name="Note">An optional note.</param>
public sealed record CompleteSaleRequest(IReadOnlyList<PaymentRequest>? Payments, bool? Print, string? Note);
