// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>What the planner decided for a sale: the cash rounding, the payable amount, the net payments and the change.</summary>
/// <param name="RoundingAdjustment">The cash rounding adjustment (0 unless a CASH payment takes part).</param>
/// <param name="Payable">Total plus the rounding adjustment.</param>
/// <param name="PaidTotal">The sum of the net payments (equals <paramref name="Payable"/>).</param>
/// <param name="ChangeTotal">The change given back; never negative.</param>
/// <param name="Payments">The payments in the order the client sent them.</param>
public sealed record PaymentPlan(decimal RoundingAdjustment, decimal Payable, decimal PaidTotal, decimal ChangeTotal, IReadOnlyList<PlannedPayment> Payments);
