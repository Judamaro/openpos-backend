// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>One payment received on a customer credit account (CLI-04 RN-5) as the cash ledger records it.</summary>
/// <param name="PaymentId">The credit payment (idempotency key of the ledger line).</param>
/// <param name="MethodId">The payment method; never STORE_CREDIT.</param>
/// <param name="Kind">Snapshot of the method kind.</param>
/// <param name="Amount">The amount received.</param>
public sealed record CustomerCreditPaymentEntry(Guid PaymentId, Guid MethodId, PaymentMethodKind Kind, decimal Amount);
