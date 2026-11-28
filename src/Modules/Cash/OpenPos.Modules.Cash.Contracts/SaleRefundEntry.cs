// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>One refunded payment of a voided sale.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Kind">Snapshot of the method kind.</param>
/// <param name="Amount">The amount returned.</param>
public sealed record SaleRefundEntry(Guid MethodId, PaymentMethodKind Kind, decimal Amount);
