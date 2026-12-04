// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>What the planner decided for an installment of a layaway (PAG-03).</summary>
/// <param name="CompletesSale">Whether the installment reaches what was pending and so completes the sale.</param>
/// <param name="Plan">
/// The payments with their net amounts and change. When <paramref name="CompletesSale"/> it carries the cash rounding of the final installment and its payable
/// amount; otherwise the rounding is zero and <see cref="PaymentPlan.PaidTotal"/> is the sum of the net amounts.
/// </param>
public sealed record InstallmentPlan(bool CompletesSale, PaymentPlan Plan);
