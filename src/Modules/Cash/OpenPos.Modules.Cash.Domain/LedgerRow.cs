// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>One ledger line as the expected-cash arithmetic needs it.</summary>
/// <param name="Type">The kind of the line.</param>
/// <param name="Kind">The kind of the payment method.</param>
/// <param name="MethodId">The payment method, or <c>null</c>.</param>
/// <param name="Amount">The positive amount.</param>
public sealed record LedgerRow(EntryType Type, PaymentKind Kind, Guid? MethodId, decimal Amount);
