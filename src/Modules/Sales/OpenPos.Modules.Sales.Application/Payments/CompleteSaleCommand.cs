// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>
/// POST /sales/{id}/complete (PAG-01): in one transaction validates the payments, re-resolves the taxes, takes the stock out (INV-02), numbers the
/// ticket, records the payments in the cash session and completes the sale. Retries with the same <c>Idempotency-Key</c> return the same sale.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Payments">The payments, at most 5.</param>
/// <param name="Print">A hint that the client prints the receipt now; the server does not print.</param>
/// <param name="Note">An optional note of the sale (scanned for card numbers like every free text).</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
public sealed record CompleteSaleCommand(Guid SaleId, int ExpectedVersion, IReadOnlyList<PaymentRequest> Payments, bool Print, string? Note, string? IdempotencyKey)
    : ICommand<SaleDto>, IIdempotentCommand;
