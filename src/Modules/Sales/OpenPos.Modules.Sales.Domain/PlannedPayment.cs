// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>A payment after the planner settled the change: <paramref name="Amount"/> is what stays in the cash drawer (tendered minus change).</summary>
/// <param name="Input">The payment the client sent.</param>
/// <param name="Amount">The net amount applied to the sale.</param>
/// <param name="TenderedAmount">The money handed over (CASH only).</param>
/// <param name="ChangeAmount">The change given back for this payment.</param>
public sealed record PlannedPayment(PaymentInput Input, decimal Amount, decimal? TenderedAmount, decimal ChangeAmount);
