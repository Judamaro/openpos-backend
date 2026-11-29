// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Expected amount of one non-cash payment method: sales minus refunds.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Kind">The kind of the payment method.</param>
/// <param name="Expected">The payments minus the refunds.</param>
public sealed record MethodExpected(Guid MethodId, PaymentKind Kind, decimal Expected);
