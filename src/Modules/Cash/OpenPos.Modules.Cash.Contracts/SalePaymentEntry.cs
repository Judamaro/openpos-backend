// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>One payment of a sale as the cash ledger records it.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Kind">Snapshot of the method kind.</param>
/// <param name="Amount">Applied to the sale (without the change).</param>
/// <param name="TenderedAmount">Only CASH: what the customer handed over. The ledger records <c>tendered - change</c> (PAG-02 RN-2).</param>
/// <param name="ChangeAmount">Only CASH: the change given back.</param>
public sealed record SalePaymentEntry(Guid MethodId, PaymentMethodKind Kind, decimal Amount, decimal? TenderedAmount = null, decimal ChangeAmount = 0m);
