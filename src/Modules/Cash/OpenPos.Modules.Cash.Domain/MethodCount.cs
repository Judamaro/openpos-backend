// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>What the cashier counted for a non-cash payment method (the total of the vouchers).</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The counted amount.</param>
public sealed record MethodCount(Guid MethodId, decimal Amount);
